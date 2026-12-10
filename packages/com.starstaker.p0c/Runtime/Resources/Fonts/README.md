# 中文字体

`NotoSansSC-Regular-GB2312.ttf`：Noto Sans SC Regular 的子集，只留 ASCII、GB2312 的一二级汉字（6763 个）与常用标点，约 2.4 MB。
许可是 SIL Open Font License 1.1（见 `NotoSansSC-LICENSE.txt`），可以随游戏分发。

来源：npm 包 `@expo-google-fonts/noto-sans-sc` 0.4.4 里的 `NotoSansSC_400Regular.ttf`，用 fonttools 的子集工具裁出来（保留全部排版特性，去掉微调指令）。
界面里用到 GB2312 以外的字时，改裁字的范围重新生成，或者换回完整的字体（约 10 MB）。

客户端在 `GearUi.cs` 的 `ApplyCjkFont` 里用 `Resources.Load<Font>("Fonts/NotoSansSC-Regular-GB2312")` 取它；取不到才退回系统里的中文字体。
