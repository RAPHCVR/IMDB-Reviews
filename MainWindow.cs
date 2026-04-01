using ImdbAiDesktop.Core.Localization;
using ImdbAiDesktop.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using WinRT.Interop;

namespace ImdbAiDesktop;

public sealed class MainWindow : Window
{
    private readonly AppWindow? appWindow;
    private MainPage? shellPage;

    public MainWindow()
    {
        Title = AppText.Get("App.MainWindowTitle");
        TryApplySystemBackdrop();

        shellPage = new MainPage();
        Content = shellPage;
        appWindow = TryGetAppWindow();

        InitializeWindowChrome();

        Activated += MainWindow_Activated;
        Closed += MainWindow_Closed;
    }

    public Task RunAutomationScenarioIfRequestedAsync()
        => shellPage?.RunAutomationScenarioIfRequestedAsync() ?? Task.CompletedTask;

    private void TryApplySystemBackdrop()
    {
        try
        {
            SystemBackdrop = new MicaBackdrop();
        }
        catch (Exception)
        {
            try
            {
                SystemBackdrop = new DesktopAcrylicBackdrop();
            }
            catch (Exception)
            {
                // Fall back to the default solid window background if the OS or runtime
                // cannot apply a system backdrop in this environment.
            }
        }
    }

    private void InitializeWindowChrome()
    {
        if (shellPage is null)
        {
            return;
        }

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(shellPage.GetWindowTitleBarElement());
        shellPage.ActualThemeChanged += ShellPage_ActualThemeChanged;
        shellPage.SizeChanged += ShellPage_SizeChanged;
        shellPage.SetWindowActiveState(true);

        if (appWindow is null || !AppWindowTitleBar.IsCustomizationSupported())
        {
            return;
        }

        ApplyWindowIcons();
        appWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        ApplyWindowTitleBarTheme();
        UpdateWindowTitleBarInsets();
    }

    private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        shellPage?.SetWindowActiveState(args.WindowActivationState != WindowActivationState.Deactivated);
    }

    private void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        Activated -= MainWindow_Activated;
        Closed -= MainWindow_Closed;

        if (shellPage is not null)
        {
            shellPage.ActualThemeChanged -= ShellPage_ActualThemeChanged;
            shellPage.SizeChanged -= ShellPage_SizeChanged;
        }
    }

    private void ShellPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        ApplyWindowTitleBarTheme();
    }

    private void ShellPage_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        UpdateWindowTitleBarInsets();
    }

    private void UpdateWindowTitleBarInsets()
    {
        if (appWindow is null || shellPage is null)
        {
            return;
        }

        shellPage.UpdateWindowTitleBarInsets(
            appWindow.TitleBar.LeftInset,
            appWindow.TitleBar.RightInset);
    }

    private void ApplyWindowTitleBarTheme()
    {
        if (appWindow is null || shellPage is null || !AppWindowTitleBar.IsCustomizationSupported())
        {
            return;
        }

        var useLightTheme = shellPage.ActualTheme == ElementTheme.Light ||
            (shellPage.ActualTheme == ElementTheme.Default &&
             Application.Current.RequestedTheme == ApplicationTheme.Light);

        var foreground = useLightTheme
            ? Color.FromArgb(0xFF, 0x18, 0x1C, 0x23)
            : Color.FromArgb(0xFF, 0xF3, 0xF4, 0xF6);
        var inactiveForeground = useLightTheme
            ? Color.FromArgb(0x99, 0x18, 0x1C, 0x23)
            : Color.FromArgb(0x99, 0xF3, 0xF4, 0xF6);
        var hoverBackground = useLightTheme
            ? Color.FromArgb(0x12, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF);
        var pressedBackground = useLightTheme
            ? Color.FromArgb(0x20, 0x00, 0x00, 0x00)
            : Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF);
        var titleBar = appWindow.TitleBar;

        titleBar.BackgroundColor = Colors.Transparent;
        titleBar.InactiveBackgroundColor = Colors.Transparent;
        titleBar.ForegroundColor = foreground;
        titleBar.InactiveForegroundColor = inactiveForeground;

        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonForegroundColor = foreground;
        titleBar.ButtonInactiveForegroundColor = inactiveForeground;
        titleBar.ButtonHoverBackgroundColor = hoverBackground;
        titleBar.ButtonPressedBackgroundColor = pressedBackground;
        titleBar.ButtonHoverForegroundColor = foreground;
        titleBar.ButtonPressedForegroundColor = foreground;
    }

    private void ApplyWindowIcons()
    {
        if (appWindow is null)
        {
            return;
        }

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (!File.Exists(iconPath))
        {
            return;
        }

        try
        {
            appWindow.SetIcon(iconPath);
            appWindow.SetTaskbarIcon(iconPath);
            appWindow.SetTitleBarIcon(iconPath);
        }
        catch
        {
            // Keep the window usable even if icon assignment is unsupported in this environment.
        }
    }

    private AppWindow? TryGetAppWindow()
    {
        try
        {
            return AppWindow.GetFromWindowId(
                Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this)));
        }
        catch
        {
            return null;
        }
    }
}
