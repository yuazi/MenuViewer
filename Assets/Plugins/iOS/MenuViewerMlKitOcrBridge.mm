#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>

#if __has_include(<MLKitTextRecognition/MLKitTextRecognition.h>) && __has_include(<MLKitTextRecognitionCommon/MLKitTextRecognitionCommon.h>)
#import <MLKitTextRecognition/MLKitTextRecognition.h>
#import <MLKitTextRecognitionCommon/MLKitTextRecognitionCommon.h>
#import <MLKitVision/MLKitVision.h>
#define MENU_VIEWER_HAS_MLKIT 1
#else
#define MENU_VIEWER_HAS_MLKIT 0
#endif

typedef void (*MenuViewerOcrCallback)(const char *json);

static MenuViewerOcrCallback gMenuViewerOcrCallback = NULL;

static NSString *MenuViewerEscapeJson(NSString *value)
{
    if (value == nil)
    {
        return @"";
    }

    NSMutableString *escaped = [NSMutableString stringWithString:value];
    [escaped replaceOccurrencesOfString:@"\\" withString:@"\\\\" options:0 range:NSMakeRange(0, escaped.length)];
    [escaped replaceOccurrencesOfString:@"\"" withString:@"\\\"" options:0 range:NSMakeRange(0, escaped.length)];
    [escaped replaceOccurrencesOfString:@"\n" withString:@" " options:0 range:NSMakeRange(0, escaped.length)];
    [escaped replaceOccurrencesOfString:@"\r" withString:@" " options:0 range:NSMakeRange(0, escaped.length)];
    return escaped;
}

static void MenuViewerDispatchJson(NSString *json)
{
    if (gMenuViewerOcrCallback == NULL)
    {
        return;
    }

    const char *utf8 = [json UTF8String];
    gMenuViewerOcrCallback(utf8);
}

static int MenuViewerRotationDegreesForOrientation(UIImageOrientation orientation)
{
    switch (orientation)
    {
        case UIImageOrientationRight:
        case UIImageOrientationRightMirrored:
            return 90;
        case UIImageOrientationDown:
        case UIImageOrientationDownMirrored:
            return 180;
        case UIImageOrientationLeft:
        case UIImageOrientationLeftMirrored:
            return 270;
        default:
            return 0;
    }
}

static UIImageOrientation MenuViewerOrientationFromRotation(int rotationDegrees)
{
    switch (((rotationDegrees % 360) + 360) % 360)
    {
        case 90:
            return UIImageOrientationRight;
        case 180:
            return UIImageOrientationDown;
        case 270:
            return UIImageOrientationLeft;
        default:
            return UIImageOrientationUp;
    }
}

// MLKit's iOS API returns each line frame in the *original CGImage / pixel-buffer*
// coordinate space, NOT the post-orientation upright space. We rotate (and mirror,
// if applicable) the frame back to upright pixel space, then normalize by upright
// dimensions, so consumers receive a rect they can multiply by Screen.width /
// Screen.height directly. Without this, a 90° rotation produces vertical strips
// instead of horizontal text rectangles on a portrait phone.
static void MenuViewerNormalizedRectForFrame(
    CGRect frame,
    int bufferWidth,
    int bufferHeight,
    UIImageOrientation orientation,
    CGFloat *outX,
    CGFloat *outY,
    CGFloat *outW,
    CGFloat *outH)
{
    CGFloat W = (CGFloat)bufferWidth;
    CGFloat H = (CGFloat)bufferHeight;
    CGFloat xL = frame.origin.x;
    CGFloat yL = frame.origin.y;
    CGFloat wL = frame.size.width;
    CGFloat hL = frame.size.height;

    CGFloat ux, uy, uw, uh, uprightW, uprightH;

    switch (orientation)
    {
        case UIImageOrientationRight: // CW 90°
            ux = H - yL - hL; uy = xL; uw = hL; uh = wL;
            uprightW = H; uprightH = W;
            break;
        case UIImageOrientationDown: // 180°
            ux = W - xL - wL; uy = H - yL - hL; uw = wL; uh = hL;
            uprightW = W; uprightH = H;
            break;
        case UIImageOrientationLeft: // CCW 90°
            ux = yL; uy = W - xL - wL; uw = hL; uh = wL;
            uprightW = H; uprightH = W;
            break;
        case UIImageOrientationUpMirrored: // horizontal mirror
            ux = W - xL - wL; uy = yL; uw = wL; uh = hL;
            uprightW = W; uprightH = H;
            break;
        case UIImageOrientationDownMirrored: // vertical mirror
            ux = xL; uy = H - yL - hL; uw = wL; uh = hL;
            uprightW = W; uprightH = H;
            break;
        case UIImageOrientationLeftMirrored: // Left + mirror x in upright
            ux = yL; uy = W - xL - wL; uw = hL; uh = wL;
            ux = H - ux - uw;
            uprightW = H; uprightH = W;
            break;
        case UIImageOrientationRightMirrored: // Right + mirror x in upright
            ux = H - yL - hL; uy = xL; uw = hL; uh = wL;
            ux = H - ux - uw;
            uprightW = H; uprightH = W;
            break;
        case UIImageOrientationUp:
        default:
            ux = xL; uy = yL; uw = wL; uh = hL;
            uprightW = W; uprightH = H;
            break;
    }

    if (uprightW <= 0.0) uprightW = 1.0;
    if (uprightH <= 0.0) uprightH = 1.0;

    *outX = MAX(0.0, MIN(1.0, ux / uprightW));
    *outY = MAX(0.0, MIN(1.0, uy / uprightH));
    *outW = MAX(0.0, MIN(1.0, uw / uprightW));
    *outH = MAX(0.0, MIN(1.0, uh / uprightH));
}

static void MenuViewerUprightDimensionsForOrientation(
    int bufferWidth,
    int bufferHeight,
    UIImageOrientation orientation,
    int *outWidth,
    int *outHeight)
{
    switch (orientation)
    {
        case UIImageOrientationLeft:
        case UIImageOrientationLeftMirrored:
        case UIImageOrientationRight:
        case UIImageOrientationRightMirrored:
            *outWidth = bufferHeight;
            *outHeight = bufferWidth;
            break;
        default:
            *outWidth = bufferWidth;
            *outHeight = bufferHeight;
            break;
    }
}

static UIImage *MenuViewerImageFromRgbaData(NSData *rgbaData, int width, int height, UIImageOrientation orientation)
{
    if (rgbaData == nil || width <= 0 || height <= 0)
    {
        return nil;
    }

    const size_t byteCount = (size_t)width * (size_t)height * 4;
    if (rgbaData.length < byteCount)
    {
        return nil;
    }

    CGColorSpaceRef colorSpace = CGColorSpaceCreateDeviceRGB();
    CGDataProviderRef provider = CGDataProviderCreateWithCFData((__bridge CFDataRef)rgbaData);

    CGImageRef imageRef = CGImageCreate(
        width,
        height,
        8,
        32,
        (size_t)width * 4,
        colorSpace,
        kCGBitmapByteOrder32Big | kCGImageAlphaPremultipliedLast,
        provider,
        NULL,
        false,
        kCGRenderingIntentDefault);

    CGColorSpaceRelease(colorSpace);
    CGDataProviderRelease(provider);

    if (imageRef == NULL)
    {
        return nil;
    }

    UIImage *image = [UIImage imageWithCGImage:imageRef scale:1.0 orientation:orientation];
    CGImageRelease(imageRef);
    return image;
}

// Tries 4 rotations × 2 mirror states. ARFoundation's CPU image axis convention
// can require either a plain rotation OR a mirrored rotation to produce upright
// text — pure rotations alone cannot recover a flipped buffer.
static NSArray<NSNumber *> *MenuViewerOrientationAttempts(int preferredRotationDegrees)
{
    UIImageOrientation preferred = MenuViewerOrientationFromRotation(preferredRotationDegrees);
    NSArray<NSNumber *> *all = @[
        @(preferred),
        @(UIImageOrientationRight),
        @(UIImageOrientationUp),
        @(UIImageOrientationLeft),
        @(UIImageOrientationDown),
        @(UIImageOrientationRightMirrored),
        @(UIImageOrientationUpMirrored),
        @(UIImageOrientationLeftMirrored),
        @(UIImageOrientationDownMirrored),
    ];
    NSMutableArray<NSNumber *> *deduped = [NSMutableArray arrayWithCapacity:all.count];
    NSMutableSet<NSNumber *> *seen = [NSMutableSet set];
    for (NSNumber *value in all)
    {
        if ([seen containsObject:value]) continue;
        [seen addObject:value];
        [deduped addObject:value];
    }
    return deduped;
}

#if MENU_VIEWER_HAS_MLKIT
static MLKTextRecognizer *MenuViewerTextRecognizer(void)
{
    static MLKTextRecognizer *recognizer = nil;
    static dispatch_once_t onceToken;
    dispatch_once(&onceToken, ^{
        recognizer = [MLKTextRecognizer textRecognizerWithOptions:[[MLKTextRecognizerOptions alloc] init]];
    });

    return recognizer;
}

static int MenuViewerAlphaCount(NSString *text)
{
    int count = 0;
    for (NSUInteger i = 0; i < text.length; i++)
    {
        if (isalpha([text characterAtIndex:i])) count++;
    }
    return count;
}

// MLKit's iOS API does not expose per-element confidence, so we approximate
// from the recognized text itself: long, mostly-alphabetic lines are more
// likely to be real words.
static float MenuViewerLineConfidence(MLKTextLine *line)
{
    NSString *text = line.text;
    if (text.length == 0) return 0.0f;
    int alphaCount = MenuViewerAlphaCount(text);
    if (alphaCount == 0) return 0.0f;
    float alphaRatio = (float)alphaCount / (float)text.length;
    float lengthScore = MIN(1.0f, (float)text.length / 20.0f);
    return alphaRatio * 0.6f + lengthScore * 0.4f;
}

// Score rewards multi-line substantive results. Tiny fragments ("A", "il")
// contribute 0; one long garbage line can't beat three real menu lines.
static int MenuViewerScoreResult(MLKText *result)
{
    if (result == nil) return 0;
    int perLineSum = 0;
    int substantialLines = 0;
    for (MLKTextBlock *block in result.blocks)
    {
        for (MLKTextLine *line in block.lines)
        {
            int alphaCount = MenuViewerAlphaCount(line.text);
            if (alphaCount < 3) continue;
            substantialLines++;
            float conf = MenuViewerLineConfidence(line);
            perLineSum += (int)((float)alphaCount * conf * 100.0f);
        }
    }
    return perLineSum * MAX(1, substantialLines);
}

static NSString *MenuViewerJsonForResult(
    MLKText *result,
    NSError *error,
    int width,
    int height,
    int frameId,
    double timestamp,
    int rotationDegrees,
    UIImageOrientation orientation,
    int attemptCount)
{
    NSString *errorMessage = error == nil ? @"" : MenuViewerEscapeJson(error.localizedDescription);
    int imageWidth = width;
    int imageHeight = height;
    MenuViewerUprightDimensionsForOrientation(width, height, orientation, &imageWidth, &imageHeight);
    NSMutableString *json = [NSMutableString stringWithFormat:
        @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":%d,\"imageWidth\":%d,\"imageHeight\":%d,\"errorMessage\":\"%@\",\"lines\":[",
        frameId,
        timestamp,
        rotationDegrees,
        attemptCount,
        imageWidth,
        imageHeight,
        errorMessage];

    BOOL first = YES;
    if (result != nil)
    {
        for (MLKTextBlock *block in result.blocks)
        {
            for (MLKTextLine *line in block.lines)
            {
                CGFloat x = 0.0, y = 0.0, w = 0.0, h = 0.0;
                MenuViewerNormalizedRectForFrame(line.frame, width, height, orientation, &x, &y, &w, &h);
                float c = MenuViewerLineConfidence(line);

                if (!first)
                {
                    [json appendString:@","];
                }

                first = NO;
                [json appendFormat:@"{\"text\":\"%@\",\"confidence\":%.4f,\"x\":%.5f,\"y\":%.5f,\"width\":%.5f,\"height\":%.5f}",
                    MenuViewerEscapeJson(line.text),
                    c,
                    x,
                    y,
                    w,
                    h];
            }
        }
    }

    [json appendString:@"]}"];
    return json;
}

@interface MenuViewerOcrCtx : NSObject
@property (nonatomic) int frameId;
@property (nonatomic) double timestamp;
@property (nonatomic, strong) NSData *rgbaData;
@property (nonatomic) int width;
@property (nonatomic) int height;
@property (nonatomic, strong) NSArray<NSNumber *> *orientationAttempts;
@property (nonatomic) int bestScore;
@property (nonatomic, strong) NSString *bestJson;
@property (nonatomic) int bestRotationDegrees;
@end
@implementation MenuViewerOcrCtx
@end

// Once we see a clearly-good result, skip remaining orientations to save CPU.
// A 3-line menu like "Veggie Burger / Chicken Ramen / Caesar Salad" scores
// ≈ 8000+; 3 lines of mid-length OCR garbage tops out around 5000.
static const int kMenuViewerStrongScore = 6000;

static void MenuViewerRecognizeNext(MenuViewerOcrCtx *ctx, NSUInteger attemptIndex);

static void MenuViewerFinalizeBest(MenuViewerOcrCtx *ctx)
{
    NSString *json = ctx.bestJson;
    if (json == nil)
    {
        int imageWidth = ctx.width;
        int imageHeight = ctx.height;
        if (ctx.bestRotationDegrees == 90 || ctx.bestRotationDegrees == 270)
        {
            imageWidth = ctx.height;
            imageHeight = ctx.width;
        }
        json = [NSString stringWithFormat:
            @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":%lu,\"imageWidth\":%d,\"imageHeight\":%d,\"errorMessage\":\"No text recognized\",\"lines\":[]}",
            ctx.frameId,
            ctx.timestamp,
            ctx.bestRotationDegrees,
            (unsigned long)ctx.orientationAttempts.count,
            imageWidth,
            imageHeight];
    }
    dispatch_async(dispatch_get_main_queue(), ^{
        MenuViewerDispatchJson(json);
    });
}

static void MenuViewerRecognizeNext(MenuViewerOcrCtx *ctx, NSUInteger attemptIndex)
{
    if (attemptIndex >= ctx.orientationAttempts.count)
    {
        MenuViewerFinalizeBest(ctx);
        return;
    }

    UIImageOrientation orientation = (UIImageOrientation)ctx.orientationAttempts[attemptIndex].intValue;
    int rotationDegrees = MenuViewerRotationDegreesForOrientation(orientation);
    UIImage *image = MenuViewerImageFromRgbaData(ctx.rgbaData, ctx.width, ctx.height, orientation);
    if (image == nil)
    {
        MenuViewerRecognizeNext(ctx, attemptIndex + 1);
        return;
    }

    MLKVisionImage *visionImage = [[MLKVisionImage alloc] initWithImage:image];
    visionImage.orientation = image.imageOrientation;

    [MenuViewerTextRecognizer() processImage:visionImage completion:^(MLKText * _Nullable result, NSError * _Nullable error) {
        int score = MenuViewerScoreResult(result);
        if (score > ctx.bestScore)
        {
            ctx.bestScore = score;
            ctx.bestRotationDegrees = rotationDegrees;
            ctx.bestJson = MenuViewerJsonForResult(
                result,
                error,
                ctx.width,
                ctx.height,
                ctx.frameId,
                ctx.timestamp,
                rotationDegrees,
                orientation,
                (int)(attemptIndex + 1));
        }

        if (ctx.bestScore >= kMenuViewerStrongScore)
        {
            MenuViewerFinalizeBest(ctx);
            return;
        }

        MenuViewerRecognizeNext(ctx, attemptIndex + 1);
    }];
}
#endif

extern "C"
{
    void _MenuViewer_SetOcrCallback(MenuViewerOcrCallback callback)
    {
        gMenuViewerOcrCallback = callback;
    }

    void _MenuViewer_RecognizeTextRgba(const unsigned char *rgba, int width, int height, int rotationDegrees, int frameId, double timestamp)
    {
#if MENU_VIEWER_HAS_MLKIT
        if (rgba == NULL || width <= 0 || height <= 0)
        {
            MenuViewerDispatchJson([NSString stringWithFormat:@"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":1,\"imageWidth\":%d,\"imageHeight\":%d,\"errorMessage\":\"Invalid image data\",\"lines\":[]}", frameId, timestamp, rotationDegrees, width, height]);
            return;
        }

        NSData *rgbaData = [NSData dataWithBytes:rgba length:(NSUInteger)width * (NSUInteger)height * 4];

        MenuViewerOcrCtx *ctx = [[MenuViewerOcrCtx alloc] init];
        ctx.frameId = frameId;
        ctx.timestamp = timestamp;
        ctx.rgbaData = rgbaData;
        ctx.width = width;
        ctx.height = height;
        ctx.orientationAttempts = MenuViewerOrientationAttempts(rotationDegrees);
        ctx.bestScore = 0;
        ctx.bestRotationDegrees = rotationDegrees;
        MenuViewerRecognizeNext(ctx, 0);
#else
        MenuViewerDispatchJson([NSString stringWithFormat:@"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":1,\"imageWidth\":%d,\"imageHeight\":%d,\"errorMessage\":\"ML Kit is not linked\",\"lines\":[]}", frameId, timestamp, rotationDegrees, width, height]);
#endif
    }
}
