using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using FoxSuite.App;

[assembly: AvaloniaTestApplication(typeof(FoxSuite.UiTests.TestApp))]

namespace FoxSuite.UiTests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<global::FoxSuite.App.App>()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
