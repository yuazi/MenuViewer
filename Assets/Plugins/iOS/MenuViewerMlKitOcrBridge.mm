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

static UIImage *MenuViewerImageFromRgbaData(NSData *rgbaData, int width, int height, int rotationDegrees)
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

    UIImage *image = [UIImage imageWithCGImage:imageRef scale:1.0 orientation:MenuViewerOrientationFromRotation(rotationDegrees)];
    CGImageRelease(imageRef);
    return image;
}

static void MenuViewerAppendRotation(NSMutableArray<NSNumber *> *rotations, int rotationDegrees)
{
    int normalized = ((rotationDegrees % 360) + 360) % 360;
    for (NSNumber *existing in rotations)
    {
        if (existing.intValue == normalized)
        {
            return;
        }
    }

    [rotations addObject:@(normalized)];
}

static NSArray<NSNumber *> *MenuViewerRotationAttempts(int preferredRotationDegrees)
{
    NSMutableArray<NSNumber *> *rotations = [NSMutableArray arrayWithCapacity:4];
    MenuViewerAppendRotation(rotations, preferredRotationDegrees);
    MenuViewerAppendRotation(rotations, 0);
    MenuViewerAppendRotation(rotations, 90);
    MenuViewerAppendRotation(rotations, 270);
    MenuViewerAppendRotation(rotations, 180);
    return rotations;
}

#if MENU_VIEWER_HAS_MLKIT
static NSInteger MenuViewerLineCount(MLKText *text)
{
    NSInteger count = 0;
    for (MLKTextBlock *block in text.blocks)
    {
        count += block.lines.count;
    }

    return count;
}

static MLKTextRecognizer *MenuViewerTextRecognizer(void)
{
    static MLKTextRecognizer *recognizer = nil;
    static dispatch_once_t onceToken;
    dispatch_once(&onceToken, ^{
        recognizer = [MLKTextRecognizer textRecognizerWithOptions:[[MLKTextRecognizerOptions alloc] init]];
    });

    return recognizer;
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

                if (!first)
                {
                    [json appendString:@","];
                }

                first = NO;
                [json appendFormat:@"{\"text\":\"%@\",\"confidence\":1.0,\"x\":%.5f,\"y\":%.5f,\"width\":%.5f,\"height\":%.5f}",
                    MenuViewerEscapeJson(line.text),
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

static void MenuViewerRecognizeAttempt(
    NSData *rgbaData,
    int width,
    int height,
    int frameId,
    double timestamp,
    NSArray<NSNumber *> *rotationAttempts,
    NSUInteger attemptIndex)
{
    int rotationDegrees = rotationAttempts[attemptIndex].intValue;
    UIImage *image = MenuViewerImageFromRgbaData(rgbaData, width, height, rotationDegrees);
    if (image == nil)
    {
        NSString *json = [NSString stringWithFormat:
            @"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":%lu,\"errorMessage\":\"Could not create image\",\"lines\":[]}",
            frameId,
            timestamp,
            rotationDegrees,
            (unsigned long)(attemptIndex + 1)];
        MenuViewerDispatchJson(json);
        return;
    }

    MLKVisionImage *visionImage = [[MLKVisionImage alloc] initWithImage:image];
    visionImage.orientation = image.imageOrientation;

    [MenuViewerTextRecognizer() processImage:visionImage completion:^(MLKText * _Nullable result, NSError * _Nullable error) {
        BOOL shouldRetry = (error != nil || result == nil || MenuViewerLineCount(result) == 0)
            && attemptIndex + 1 < rotationAttempts.count;

        if (shouldRetry)
        {
            MenuViewerRecognizeAttempt(rgbaData, width, height, frameId, timestamp, rotationAttempts, attemptIndex + 1);
            return;
        }

        NSString *json = MenuViewerJsonForResult(
            result,
            error,
            width,
            height,
            frameId,
            timestamp,
            rotationDegrees,
            (int)(attemptIndex + 1));

        dispatch_async(dispatch_get_main_queue(), ^{
            MenuViewerDispatchJson(json);
        });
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
        MenuViewerRecognizeAttempt(rgbaData, width, height, frameId, timestamp, MenuViewerRotationAttempts(rotationDegrees), 0);
#else
        MenuViewerDispatchJson([NSString stringWithFormat:@"{\"frameId\":%d,\"timestamp\":%.5f,\"rotationDegrees\":%d,\"attemptCount\":1,\"errorMessage\":\"ML Kit is not linked\",\"lines\":[]}", frameId, timestamp, rotationDegrees]);
#endif
    }
}
