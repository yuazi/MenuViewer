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
    int attemptCount)
{
    NSString *errorMessage = error == nil ? @"" : MenuViewerEscapeJson(error.localizedDescription);
    NSMutableString *json = [NSMutableString stringWithFormat:
        @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":%d,\"errorMessage\":\"%@\",\"lines\":[",
        frameId,
        timestamp,
        rotationDegrees,
        attemptCount,
        errorMessage];

    BOOL first = YES;
    if (result != nil)
    {
        for (MLKTextBlock *block in result.blocks)
        {
            for (MLKTextLine *line in block.lines)
            {
                CGRect frame = line.frame;
                CGFloat x = MAX(0.0, MIN(1.0, frame.origin.x / (CGFloat)width));
                CGFloat y = MAX(0.0, MIN(1.0, frame.origin.y / (CGFloat)height));
                CGFloat w = MAX(0.0, MIN(1.0, frame.size.width / (CGFloat)width));
                CGFloat h = MAX(0.0, MIN(1.0, frame.size.height / (CGFloat)height));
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
        json = [NSString stringWithFormat:
            @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":%lu,\"errorMessage\":\"No text recognized\",\"lines\":[]}",
            ctx.frameId,
            ctx.timestamp,
            ctx.bestRotationDegrees,
            (unsigned long)ctx.orientationAttempts.count];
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
            MenuViewerDispatchJson([NSString stringWithFormat:@"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":1,\"errorMessage\":\"Invalid image data\",\"lines\":[]}", frameId, timestamp, rotationDegrees]);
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
        MenuViewerDispatchJson([NSString stringWithFormat:@"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":1,\"errorMessage\":\"ML Kit is not linked\",\"lines\":[]}", frameId, timestamp, rotationDegrees]);
#endif
    }
}
