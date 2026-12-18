# HWM artwork

| Windows and documentation | Square app icon |
| --- | --- |
| <img src="brand/Hwm.png" alt="Rounded HWM icon" width="96" height="96"> | <img src="brand/HwmSquare.png" alt="Square HWM icon" width="96" height="96"> |
| [Hwm.png](brand/Hwm.png) · 256 × 256 | [HwmSquare.png](brand/HwmSquare.png) · 1024 × 1024 |

Use [Hwm.ico](brand/Hwm.ico) for Windows executables and shortcuts. It contains 15 sizes from 16 to 256 px. Keep the rounded PNG identical to the 256 px frame. Use the square version where the platform supplies its own corner mask.

## WPF resources

Each file is a standalone resource dictionary.

| File | Contents |
| --- | --- |
| [HwmMark.xaml](brand/HwmMark.xaml) | The scalable `HwmMark` image, with separate `HwmTile` and `HwmLayers` drawings. The Windows icon uses tighter margins for small sizes. |
| [DuskLandscape.xaml](dashboard/DuskLandscape.xaml) | The `DuskLandscape` banner brush. It scales to fill the available space and keeps the sunset on the right. |
| [Icons.xaml](dashboard/Icons.xaml) | Navigation, device, and window controls. Use the geometries as stroked paths with rounded caps and joins. |
| [Palette.xaml](dashboard/Palette.xaml) | Dashboard brushes and the `InterfaceFont` fallback list. |
