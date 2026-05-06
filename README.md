# AR Menu Viewer

Unity 6 iPhone-first AR prototype that reads physical menu text, detects known food items, and overlays local catalog data such as food visuals, calories, allergies, and diet tags.

## What is included

- Unity project scaffold for editor `6000.4.2f1`.
- AR Foundation + ARKit package dependencies.
- Google ML Kit iOS native OCR bridge in `Assets/Plugins/iOS`.
- Local demo food catalog and matching pipeline.
- Runtime fallback OCR simulator for editor testing.
- EditMode and PlayMode tests for matching, stabilization, and overlay formatting.

## Local prerequisites for iPhone builds

This repo cannot install machine-level tooling by itself. Before exporting to iPhone, install:

- Unity iOS Build Support for Unity `6000.4.2f1`.
- Full Xcode with the iPhoneOS SDK selected through `xcode-select`.
- CocoaPods, so the generated Xcode project can resolve `GoogleMLKit/TextRecognition`.

After Unity exports the iOS project, open a terminal in the export folder and run:

```sh
pod install
```

Then open the generated `.xcworkspace`, not the raw `.xcodeproj`.

In Unity, run `Menu Viewer > Configure iOS ARKit` after iOS Build Support is installed. That assigns the ARKit loader in XR Plug-in Management for the iOS build target.

## Demo behavior

In the editor, the app uses `FakeOcrService` to emit a sample menu. On iPhone, `ArCameraFrameOcrService` captures throttled AR camera CPU frames and submits RGBA images to the ML Kit bridge.
