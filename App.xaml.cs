using ImdbAiDesktop.Infrastructure;
using ImdbAiDesktop.Infrastructure.Support;
using ImdbAiDesktop.Core.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Text.Json;

namespace ImdbAiDesktop;

public partial class App : Application
{
    private Window? window;

    public IHost Host { get; }

    public App()
    {
        ApplyStartupLanguagePreference();
        InitializeComponent();
        Host = Microsoft.Extensions.Hosting.Host
            .CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddImdbAiDesktopInfrastructure();
                services.AddSingleton<MainWindow>();
                services.AddTransient<DashboardViewModel>();
                services.AddTransient<LibraryViewModel>();
                services.AddTransient<JobsViewModel>();
                services.AddTransient<SettingsViewModel>();
                services.AddTransient<TitleDetailsViewModel>();
            })
            .Build();
    }

    public static T GetService<T>() where T : notnull
    {
        return ((App)Current).Host.Services.GetRequiredService<T>();
    }

    public static Task RunOnMainThreadAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Current is not App app)
        {
            action();
            return Task.CompletedTask;
        }

        var dispatcherQueue = app.window?.DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
        if (dispatcherQueue is null || dispatcherQueue.HasThreadAccess)
        {
            action();
            return Task.CompletedTask;
        }

        var completionSource = new TaskCompletionSource<object?>();
        var enqueued = dispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                action();
                completionSource.SetResult(null);
            }
            catch (Exception exception)
            {
                completionSource.SetException(exception);
            }
        });

        if (!enqueued)
        {
            completionSource.SetException(new InvalidOperationException("Could not enqueue work on the main UI thread."));
        }

        return completionSource.Task;
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            await Host.StartAsync();
            await GetService<ILibraryRepository>().InitializeAsync();
            window = GetService<MainWindow>();
            window.Activate();
            _ = ((MainWindow)window).RunAutomationScenarioIfRequestedAsync();
        }
        catch (Exception exception)
        {
            ShowStartupRecoveryWindow(exception);
        }
    }

    private void ShowStartupRecoveryWindow(Exception exception)
    {
        var recoveryWindow = new Window
        {
            Title = AppText.Get("App.StartupRecoveryWindowTitle"),
        };

        recoveryWindow.Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Padding = new Thickness(28),
                Spacing = 16,
                Children =
                {
                    new InfoBar
                    {
                        IsOpen = true,
                        IsClosable = false,
                        Severity = InfoBarSeverity.Error,
                        Title = AppText.Get("App.StartupRecoveryInfoTitle"),
                        Message = AppText.Get("App.StartupRecoveryInfoMessage"),
                    },
                    new TextBlock
                    {
                        Text = AppText.Get("App.StartupRecoveryHeading"),
                        FontSize = 30,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    },
                    new TextBlock
                    {
                        Text = AppText.Get("App.StartupRecoveryGuidance"),
                        TextWrapping = TextWrapping.WrapWholeWords,
                        Foreground = Application.Current.Resources["TextFillColorSecondaryBrush"] as Brush,
                    },
                    new TextBox
                    {
                        Header = AppText.Get("App.StartupRecoveryErrorDetailsHeader"),
                        Text = exception.ToString(),
                        IsReadOnly = true,
                        AcceptsReturn = true,
                        TextWrapping = TextWrapping.Wrap,
                        MinHeight = 220,
                    },
                    new TextBox
                    {
                        Header = AppText.Get("App.StartupRecoverySettingsFileHeader"),
                        Text = AppPaths.GetDefaultSettingsPath(),
                        IsReadOnly = true,
                    },
                    new TextBox
                    {
                        Header = AppText.Get("App.StartupRecoverySecretsFileHeader"),
                        Text = AppPaths.GetDefaultSecretsPath(),
                        IsReadOnly = true,
                    },
                    new TextBox
                    {
                        Header = AppText.Get("App.StartupRecoveryDatabasePathHeader"),
                        Text = AppPaths.GetDefaultDatabasePath(),
                        IsReadOnly = true,
                    },
                },
            },
        };

        window = recoveryWindow;
        recoveryWindow.Activate();
    }

    private static void ApplyStartupLanguagePreference()
    {
        try
        {
            var settingsPath = AppPaths.GetDefaultSettingsPath();
            if (!File.Exists(settingsPath))
            {
                AppLocalization.ApplyCulture(AppLocalization.DefaultUiLanguage);
                return;
            }

            using var stream = File.OpenRead(settingsPath);
            var persisted = JsonSerializer.Deserialize<StartupLanguageSettings>(stream);
            AppLocalization.ApplyCulture(AppLocalization.Parse(persisted?.UiLanguage));
        }
        catch
        {
            AppLocalization.ApplyCulture(AppLocalization.DefaultUiLanguage);
        }
    }

    private sealed class StartupLanguageSettings
    {
        public string? UiLanguage { get; init; }
    }
}
