#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import <CoreImage/CoreImage.h>

// ─── ML Kit ──────────────────────────────────────────────────────────────────
#if __has_include(<MLKitTextRecognition/MLKitTextRecognition.h>) && \
    __has_include(<MLKitTextRecognitionCommon/MLKitTextRecognitionCommon.h>)
#import <MLKitTextRecognition/MLKitTextRecognition.h>
#import <MLKitTextRecognitionCommon/MLKitTextRecognitionCommon.h>
#import <MLKitVision/MLKitVision.h>
#define MENU_VIEWER_HAS_MLKIT 1
#else
#define MENU_VIEWER_HAS_MLKIT 0
#endif

// ─── Vision (system framework, iOS 13+, no pod required) ─────────────────────
#if __has_include(<Vision/Vision.h>)
#import <Vision/Vision.h>
#define MENU_VIEWER_HAS_VISION 1
#else
#define MENU_VIEWER_HAS_VISION 0
#endif

// ─── Tuning constants ─────────────────────────────────────────────────────────
// A Pass-A result scoring above this threshold is considered "strong" and skips
// Pass B and Vision. Below this threshold we keep trying to improve.
static const float kMenuViewerStrongQualityThreshold = 0.50f;

// After all passes, if the best result is still below this floor we log a warning.
static const float kMenuViewerMinAcceptableQuality   = 0.20f;

// ─── Callback ─────────────────────────────────────────────────────────────────
typedef void (*MenuViewerOcrCallback)(const char *json);
static MenuViewerOcrCallback gMenuViewerOcrCallback = NULL;

// ─── JSON helpers ─────────────────────────────────────────────────────────────
static NSString *MenuViewerEscapeJson(NSString *value)
{
    if (value == nil) return @"";
    NSMutableString *s = [NSMutableString stringWithString:value];
    [s replaceOccurrencesOfString:@"\\" withString:@"\\\\" options:0 range:NSMakeRange(0, s.length)];
    [s replaceOccurrencesOfString:@"\"" withString:@"\\\"" options:0 range:NSMakeRange(0, s.length)];
    [s replaceOccurrencesOfString:@"\n" withString:@" "  options:0 range:NSMakeRange(0, s.length)];
    [s replaceOccurrencesOfString:@"\r" withString:@" "  options:0 range:NSMakeRange(0, s.length)];
    return s;
}

static void MenuViewerDispatchJson(NSString *json)
{
    if (gMenuViewerOcrCallback == NULL) return;
    gMenuViewerOcrCallback([json UTF8String]);
}

// ─── Image helpers ────────────────────────────────────────────────────────────
static UIImageOrientation MenuViewerOrientationFromRotation(int rotationDegrees)
{
    switch (((rotationDegrees % 360) + 360) % 360)
    {
        case 90:  return UIImageOrientationRight;
        case 180: return UIImageOrientationDown;
        case 270: return UIImageOrientationLeft;
        default:  return UIImageOrientationUp;
    }
}

static UIImage *MenuViewerImageFromRgbaData(NSData *rgbaData, int width, int height, int rotationDegrees)
{
    if (rgbaData == nil || width <= 0 || height <= 0) return nil;
    const size_t byteCount = (size_t)width * (size_t)height * 4;
    if (rgbaData.length < byteCount) return nil;

    CGColorSpaceRef colorSpace = CGColorSpaceCreateDeviceRGB();
    CGDataProviderRef provider = CGDataProviderCreateWithCFData((__bridge CFDataRef)rgbaData);
    CGImageRef imageRef = CGImageCreate(
        width, height, 8, 32, (size_t)width * 4, colorSpace,
        kCGBitmapByteOrder32Big | kCGImageAlphaPremultipliedLast,
        provider, NULL, false, kCGRenderingIntentDefault);
    CGColorSpaceRelease(colorSpace);
    CGDataProviderRelease(provider);
    if (imageRef == NULL) return nil;

    UIImage *image = [UIImage imageWithCGImage:imageRef
                                         scale:1.0
                                   orientation:MenuViewerOrientationFromRotation(rotationDegrees)];
    CGImageRelease(imageRef);
    return image;
}

// Returns a grayscale + contrast-boosted version of source for Pass B.
// Uses a shared CIContext backed by the GPU when available.
static UIImage *MenuViewerPreprocessedImage(UIImage *source)
{
    if (source == nil) return nil;

    CIImage *ci = [CIImage imageWithCGImage:source.CGImage];
    if (ci == nil) return source;

    // Desaturate + boost contrast for better small-text separation.
    CIFilter *cc = [CIFilter filterWithName:@"CIColorControls"];
    [cc setValue:ci    forKey:kCIInputImageKey];
    [cc setValue:@0.0  forKey:kCIInputSaturationKey];  // grayscale
    [cc setValue:@1.6  forKey:kCIInputContrastKey];    // boost contrast
    [cc setValue:@0.05 forKey:kCIInputBrightnessKey];  // slight lift for dark menus
    CIImage *result = cc.outputImage;
    if (result == nil) return source;

    // Optional edge sharpening to recover soft-focus characters.
    CIFilter *sharpen = [CIFilter filterWithName:@"CISharpenLuminance"];
    if (sharpen != nil) {
        [sharpen setValue:result forKey:kCIInputImageKey];
        [sharpen setValue:@0.5  forKey:kCIInputSharpnessKey];
        result = sharpen.outputImage ?: result;
    }

    static CIContext *sharedContext = nil;
    static dispatch_once_t ctxOnce;
    dispatch_once(&ctxOnce, ^{
        sharedContext = [CIContext contextWithOptions:@{kCIContextUseSoftwareRenderer: @NO}];
    });

    CGImageRef cgOut = [sharedContext createCGImage:result fromRect:result.extent];
    if (cgOut == NULL) return source;

    UIImage *processed = [UIImage imageWithCGImage:cgOut
                                             scale:source.scale
                                       orientation:source.imageOrientation];
    CGImageRelease(cgOut);
    return processed ?: source;
}

// ─── Rotation schedule ────────────────────────────────────────────────────────
static void MenuViewerAppendRotation(NSMutableArray<NSNumber *> *rotations, int degrees)
{
    int norm = ((degrees % 360) + 360) % 360;
    for (NSNumber *n in rotations) { if (n.intValue == norm) return; }
    [rotations addObject:@(norm)];
}

static NSArray<NSNumber *> *MenuViewerRotationAttempts(int preferredDegrees)
{
    NSMutableArray<NSNumber *> *r = [NSMutableArray arrayWithCapacity:4];
    MenuViewerAppendRotation(r, preferredDegrees);
    MenuViewerAppendRotation(r, 0);
    MenuViewerAppendRotation(r, 90);
    MenuViewerAppendRotation(r, 270);
    MenuViewerAppendRotation(r, 180);
    return r;
}

#if MENU_VIEWER_HAS_MLKIT

// ─── ML Kit confidence ────────────────────────────────────────────────────────
// Heuristic fallback: longer, mostly-alpha text → higher confidence.
static float MenuViewerHeuristicLineConfidence(NSString *text)
{
    if (text.length == 0) return 0.0f;
    NSUInteger alphaCount = 0;
    for (NSUInteger i = 0; i < text.length; i++) {
        unichar c = [text characterAtIndex:i];
        if (isalpha(c)) alphaCount++;
    }
    float alphaRatio  = (float)alphaCount / (float)text.length;
    float lengthScore = MIN(1.0f, (float)text.length / 20.0f);
    return alphaRatio * 0.7f + lengthScore * 0.3f;
}

// Average per-element confidence for a line; falls back to heuristic when
// ML Kit elements report zero (which happens on some recognition paths).
static float MenuViewerMlKitLineConfidence(MLKTextLine *line)
{
    float sum = 0.0f;
    NSUInteger validCount = 0;
    for (MLKTextElement *element in line.elements) {
        float c = element.confidence;
        if (c > 1e-3f) { sum += c; validCount++; }
    }
    if (validCount > 0) return sum / (float)validCount;
    return MenuViewerHeuristicLineConfidence(line.text);
}

// Overall quality in [0,1]: blends average line confidence with line density.
static float MenuViewerResultQuality(MLKText *text)
{
    if (text == nil || text.blocks.count == 0) return 0.0f;
    NSInteger lineCount = 0;
    float confSum = 0.0f;
    for (MLKTextBlock *block in text.blocks) {
        for (MLKTextLine *line in block.lines) {
            confSum += MenuViewerMlKitLineConfidence(line);
            lineCount++;
        }
    }
    if (lineCount == 0) return 0.0f;
    float avgConf      = confSum / (float)lineCount;
    float densityScore = MIN(1.0f, lineCount / 5.0f); // 5+ lines saturates
    return avgConf * 0.6f + densityScore * 0.4f;
}

// ─── ML Kit singleton ─────────────────────────────────────────────────────────
static MLKTextRecognizer *MenuViewerTextRecognizer(void)
{
    static MLKTextRecognizer *recognizer = nil;
    static dispatch_once_t once;
    dispatch_once(&once, ^{
        recognizer = [MLKTextRecognizer textRecognizerWithOptions:[[MLKTextRecognizerOptions alloc] init]];
    });
    return recognizer;
}

// ─── JSON builder (ML Kit) ────────────────────────────────────────────────────
static NSString *MenuViewerJsonForResult(
    MLKText      *result,
    NSError      *error,
    int           width,
    int           height,
    int           frameId,
    double        timestamp,
    int           rotationDegrees,
    int           attemptCount,
    float         qualityScore,
    NSString     *ocrEngine)
{
    NSString *errorMsg = error ? MenuViewerEscapeJson(error.localizedDescription) : @"";
    NSMutableString *json = [NSMutableString stringWithFormat:
        @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,"
         "\"attemptCount\":%d,\"errorMessage\":\"%@\","
         "\"qualityScore\":%.4f,\"ocrEngine\":\"%@\",\"lines\":[",
        frameId, timestamp, rotationDegrees,
        attemptCount, errorMsg,
        qualityScore, ocrEngine];

    BOOL first = YES;
    if (result != nil) {
        for (MLKTextBlock *block in result.blocks) {
            for (MLKTextLine *line in block.lines) {
                CGRect frame = line.frame;
                CGFloat x = MAX(0.0, MIN(1.0, frame.origin.x / (CGFloat)width));
                CGFloat y = MAX(0.0, MIN(1.0, frame.origin.y / (CGFloat)height));
                CGFloat w = MAX(0.0, MIN(1.0, frame.size.width  / (CGFloat)width));
                CGFloat h = MAX(0.0, MIN(1.0, frame.size.height / (CGFloat)height));
                float   c = MenuViewerMlKitLineConfidence(line);

                if (!first) [json appendString:@","];
                first = NO;
                [json appendFormat:
                    @"{\"text\":\"%@\",\"confidence\":%.4f,"
                     "\"x\":%.5f,\"y\":%.5f,\"width\":%.5f,\"height\":%.5f}",
                    MenuViewerEscapeJson(line.text), c, x, y, w, h];
            }
        }
    }

    [json appendString:@"]}"];
    return json;
}

// ─── Context object ───────────────────────────────────────────────────────────
// Carries all state through the async pass chain so blocks capture one object.
@interface MenuViewerOcrContext : NSObject
@property (nonatomic) int frameId;
@property (nonatomic) double timestamp;
@property (nonatomic, strong) NSData *rgbaData;
@property (nonatomic) int width;
@property (nonatomic) int height;
@property (nonatomic, strong) NSArray<NSNumber *> *rotationAttempts;
// Best result accumulated across all passes.
@property (nonatomic) float bestQuality;
@property (nonatomic) int bestRotation;
@property (nonatomic, strong) NSString *bestJson;
@end
@implementation MenuViewerOcrContext
@end

// ─── Forward declarations ─────────────────────────────────────────────────────
static void MenuViewerRunPassA(MenuViewerOcrContext *ctx, NSUInteger rotationIndex);
static void MenuViewerRunPassB(MenuViewerOcrContext *ctx);
static void MenuViewerDispatchBestResult(MenuViewerOcrContext *ctx);

// ─── Pass A: ML Kit on original image, all rotations ─────────────────────────
static void MenuViewerRunPassA(MenuViewerOcrContext *ctx, NSUInteger rotationIndex)
{
    int rotation = ctx.rotationAttempts[rotationIndex].intValue;
    UIImage *image = MenuViewerImageFromRgbaData(ctx.rgbaData, ctx.width, ctx.height, rotation);
    if (image == nil) {
        if (rotationIndex + 1 < ctx.rotationAttempts.count)
            MenuViewerRunPassA(ctx, rotationIndex + 1);
        else
            MenuViewerRunPassB(ctx);
        return;
    }

    MLKVisionImage *vi = [[MLKVisionImage alloc] initWithImage:image];
    vi.orientation = image.imageOrientation;

    [MenuViewerTextRecognizer() processImage:vi completion:^(MLKText *mlkResult, NSError *mlkError) {
        if (mlkResult != nil && mlkResult.blocks.count > 0) {
            float quality = MenuViewerResultQuality(mlkResult);
            if (quality > ctx.bestQuality) {
                ctx.bestQuality  = quality;
                ctx.bestRotation = rotation;
                ctx.bestJson     = MenuViewerJsonForResult(
                    mlkResult, mlkError,
                    ctx.width, ctx.height,
                    ctx.frameId, ctx.timestamp,
                    rotation, (int)(rotationIndex + 1),
                    quality, @"mlkit");
            }

            if (quality >= kMenuViewerStrongQualityThreshold) {
                // Strong result — skip remaining rotations and passes.
                dispatch_async(dispatch_get_main_queue(), ^{ MenuViewerDispatchJson(ctx.bestJson); });
                return;
            }
        }

        if (rotationIndex + 1 < ctx.rotationAttempts.count)
            MenuViewerRunPassA(ctx, rotationIndex + 1);
        else
            MenuViewerRunPassB(ctx);
    }];
}

// ─── Pass B: ML Kit on preprocessed (grayscale + contrast) image ─────────────
static void MenuViewerRunPassB(MenuViewerOcrContext *ctx)
{
    UIImage *raw = MenuViewerImageFromRgbaData(
        ctx.rgbaData, ctx.width, ctx.height, ctx.bestRotation);
    if (raw == nil) {
        MenuViewerDispatchBestResult(ctx);
        return;
    }

    UIImage *processed = MenuViewerPreprocessedImage(raw);
    MLKVisionImage *vi = [[MLKVisionImage alloc] initWithImage:processed];
    vi.orientation = processed.imageOrientation;

    int passBAttemptCount = (int)ctx.rotationAttempts.count + 1;

    [MenuViewerTextRecognizer() processImage:vi completion:^(MLKText *mlkResult, NSError *mlkError) {
        if (mlkResult != nil && mlkResult.blocks.count > 0) {
            float quality = MenuViewerResultQuality(mlkResult);
            if (quality > ctx.bestQuality) {
                ctx.bestQuality  = quality;
                ctx.bestJson     = MenuViewerJsonForResult(
                    mlkResult, mlkError,
                    ctx.width, ctx.height,
                    ctx.frameId, ctx.timestamp,
                    ctx.bestRotation, passBAttemptCount,
                    quality, @"mlkit_preprocessed");
            }
        }

        // If still below threshold, try Vision handwriting fallback.
        if (ctx.bestQuality < kMenuViewerStrongQualityThreshold) {
#if MENU_VIEWER_HAS_VISION
            // MenuViewerRunVision is defined below; call it synchronously on this thread.
            // It will dispatch to main queue when done.
            UIImage *fallbackImage = MenuViewerImageFromRgbaData(
                ctx.rgbaData, ctx.width, ctx.height, ctx.bestRotation);
            if (fallbackImage != nil) {
                CGImageRef cgRef = fallbackImage.CGImage;
                if (cgRef != NULL) {
                    __block float visionQuality = 0.0f;
                    __block NSString *visionJson = nil;

                    int totalAttempts = passBAttemptCount + 1;
                    NSString *capturedBestJson = ctx.bestJson; // capture for block

                    VNRecognizeTextRequest *req = [[VNRecognizeTextRequest alloc]
                        initWithCompletionHandler:^(VNRequest *r, NSError *e) {
                            NSArray<VNRecognizedTextObservation *> *obs =
                                (NSArray<VNRecognizedTextObservation *> *)r.results;

                            // Collect lines.
                            NSMutableArray *lines = [NSMutableArray array];
                            float confSum = 0.0f;
                            for (VNRecognizedTextObservation *o in obs) {
                                VNRecognizedText *top = [o topCandidates:1].firstObject;
                                if (!top || top.string.length == 0) continue;
                                CGRect bbox = o.boundingBox;
                                // Vision uses bottom-left origin — flip Y.
                                CGFloat vx = bbox.origin.x;
                                CGFloat vy = 1.0 - bbox.origin.y - bbox.size.height;
                                CGFloat vw = bbox.size.width;
                                CGFloat vh = bbox.size.height;
                                confSum += top.confidence;
                                [lines addObject:@{
                                    @"t": top.string,
                                    @"c": @(top.confidence),
                                    @"x": @(vx), @"y": @(vy),
                                    @"w": @(vw), @"h": @(vh)
                                }];
                            }

                            if (lines.count == 0) return;

                            float avgConf   = confSum / (float)lines.count;
                            float density   = MIN(1.0f, lines.count / 5.0f);
                            visionQuality   = avgConf * 0.6f + density * 0.4f;

                            NSString *errorMsg = e ? MenuViewerEscapeJson(e.localizedDescription) : @"";
                            NSMutableString *j = [NSMutableString stringWithFormat:
                                @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,"
                                 "\"attemptCount\":%d,\"errorMessage\":\"%@\","
                                 "\"qualityScore\":%.4f,\"ocrEngine\":\"vision\",\"lines\":[",
                                ctx.frameId, ctx.timestamp, ctx.bestRotation,
                                totalAttempts, errorMsg, visionQuality];
                            BOOL first = YES;
                            for (NSDictionary *ln in lines) {
                                if (!first) [j appendString:@","];
                                first = NO;
                                [j appendFormat:
                                    @"{\"text\":\"%@\",\"confidence\":%.4f,"
                                     "\"x\":%.5f,\"y\":%.5f,\"width\":%.5f,\"height\":%.5f}",
                                    MenuViewerEscapeJson(ln[@"t"]),
                                    [ln[@"c"] floatValue],
                                    [ln[@"x"] floatValue], [ln[@"y"] floatValue],
                                    [ln[@"w"] floatValue], [ln[@"h"] floatValue]];
                            }
                            [j appendString:@"]}"];
                            visionJson = j;
                        }];

                    req.recognitionLevel = VNRequestTextRecognitionLevelAccurate;
                    req.usesLanguageCorrection = YES;

                    // Prefer revision 3 (iOS 16+) for improved handwriting; fall back to 2.
                    if (@available(iOS 16.0, *)) {
                        NSError *revErr = nil;
                        if ([VNRecognizeTextRequest supportsRevision:VNRecognizeTextRequestRevision3
                                                               error:&revErr] && revErr == nil) {
                            req.revision = VNRecognizeTextRequestRevision3;
                        }
                    }

                    NSError *handlerError = nil;
                    VNImageRequestHandler *handler =
                        [[VNImageRequestHandler alloc] initWithCGImage:cgRef options:@{}];
                    [handler performRequests:@[req] error:&handlerError];
                    // performRequests:error: is synchronous; visionJson is set here.

                    // Pick best result.
                    NSString *finalJson = nil;
                    if (visionJson != nil && visionQuality >= ctx.bestQuality) {
                        finalJson = visionJson;
                    } else {
                        finalJson = capturedBestJson;
                    }

                    if (finalJson == nil) {
                        // Nothing worked — emit empty result.
                        finalJson = [NSString stringWithFormat:
                            @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,"
                             "\"attemptCount\":%d,\"errorMessage\":\"No text recognized\","
                             "\"qualityScore\":0.0,\"ocrEngine\":\"none\",\"lines\":[]}",
                            ctx.frameId, ctx.timestamp, ctx.bestRotation, totalAttempts];
                    }

                    if (ctx.bestQuality < kMenuViewerMinAcceptableQuality) {
                        NSLog(@"[MenuViewerOCR] Low quality result (%.2f) for frame %d — "
                              @"consider improving lighting or camera distance.", ctx.bestQuality, ctx.frameId);
                    }

                    dispatch_async(dispatch_get_main_queue(), ^{ MenuViewerDispatchJson(finalJson); });
                    return;
                }
            }
#endif // MENU_VIEWER_HAS_VISION
        }

        MenuViewerDispatchBestResult(ctx);
    }];
}

// ─── Dispatch helpers ─────────────────────────────────────────────────────────
static void MenuViewerDispatchBestResult(MenuViewerOcrContext *ctx)
{
    NSString *json = ctx.bestJson;
    if (json == nil) {
        json = [NSString stringWithFormat:
            @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,"
             "\"attemptCount\":%lu,\"errorMessage\":\"No text recognized\","
             "\"qualityScore\":0.0,\"ocrEngine\":\"none\",\"lines\":[]}",
            ctx.frameId, ctx.timestamp, ctx.bestRotation,
            (unsigned long)ctx.rotationAttempts.count];
    }

    if (ctx.bestQuality < kMenuViewerMinAcceptableQuality) {
        NSLog(@"[MenuViewerOCR] Low quality result (%.2f) for frame %d.", ctx.bestQuality, ctx.frameId);
    }

    dispatch_async(dispatch_get_main_queue(), ^{ MenuViewerDispatchJson(json); });
}

#endif // MENU_VIEWER_HAS_MLKIT

// ─── C entry points (called from Unity via P/Invoke) ─────────────────────────
extern "C"
{
    void _MenuViewer_SetOcrCallback(MenuViewerOcrCallback callback)
    {
        gMenuViewerOcrCallback = callback;
    }

    void _MenuViewer_RecognizeTextRgba(
        const unsigned char *rgba,
        int width,
        int height,
        int rotationDegrees,
        int frameId,
        double timestamp)
    {
#if MENU_VIEWER_HAS_MLKIT
        if (rgba == NULL || width <= 0 || height <= 0) {
            MenuViewerDispatchJson([NSString stringWithFormat:
                @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,"
                 "\"attemptCount\":1,\"errorMessage\":\"Invalid image data\","
                 "\"qualityScore\":0.0,\"ocrEngine\":\"none\",\"lines\":[]}",
                frameId, timestamp, rotationDegrees]);
            return;
        }

        NSData *rgbaData = [NSData dataWithBytes:rgba
                                          length:(NSUInteger)width * (NSUInteger)height * 4];

        MenuViewerOcrContext *ctx = [[MenuViewerOcrContext alloc] init];
        ctx.frameId         = frameId;
        ctx.timestamp       = timestamp;
        ctx.rgbaData        = rgbaData;
        ctx.width           = width;
        ctx.height          = height;
        ctx.rotationAttempts = MenuViewerRotationAttempts(rotationDegrees);
        ctx.bestQuality     = 0.0f;
        ctx.bestRotation    = rotationDegrees; // default for Pass B if Pass A finds nothing

        MenuViewerRunPassA(ctx, 0);
#else
        MenuViewerDispatchJson([NSString stringWithFormat:
            @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,"
             "\"attemptCount\":1,\"errorMessage\":\"ML Kit is not linked\","
             "\"qualityScore\":0.0,\"ocrEngine\":\"none\",\"lines\":[]}",
            frameId, timestamp, rotationDegrees]);
#endif
    }
}
