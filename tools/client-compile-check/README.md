# 客户端编译检查

不开 Unity 就检查 `packages/com.starstaker.p0c/Runtime` 里对战客户端的文件（P0cApp、GearUi、ArenaView、NetSocket 等）和两个还留着的单机原型（StarSystemApp、LeisureApp）能不能编译：
用 NuGet 上的 UnityEngine 参考程序集（2021.3）加 `Stubs.cs` 里 UnityEngine.InputSystem 的空壳。

    dotnet build tools/client-compile-check

它只查编译，不查运行；Unity 版本与真实的 InputSystem 以 Unity 编辑器里的结果为准。客户端用到新的输入控件时，在 `Stubs.cs` 里补一个同名的字段。
