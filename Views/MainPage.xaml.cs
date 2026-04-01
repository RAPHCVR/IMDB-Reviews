using ImdbAiDesktop.Core.Localization;
using Microsoft.UI.Xaml.Media.Imaging;

namespace ImdbAiDesktop.Views;

public sealed partial class MainPage : Page
{
    private const string AutomationScenarioEnvironmentVariable = "IMDB_AI_DESKTOP_AUTOMATION_SCENARIO";
    private const string AutomationResultPathEnvironmentVariable = "IMDB_AI_DESKTOP_AUTOMATION_RESULT_PATH";
    private const string AutomationQueryEnvironmentVariable = "IMDB_AI_DESKTOP_AUTOMATION_QUERY";
    private const string AutomationReviewKeywordEnvironmentVariable = "IMDB_AI_DESKTOP_AUTOMATION_REVIEW_KEYWORD";
    private const string AutomationExitAfterEnvironmentVariable = "IMDB_AI_DESKTOP_AUTOMATION_EXIT_AFTER";
    private const string StartPageEnvironmentVariable = "IMDB_AI_DESKTOP_START_PAGE";
    private const string StartPageParameterEnvironmentVariable = "IMDB_AI_DESKTOP_START_PARAMETER";
    private const string FullSmokeScenario = "full-smoke";
    private const string PrimeCurrentPageScenario = "prime-current-page";

    private readonly IReadOnlyDictionary<string, Func<Page>> pageFactories;
    private readonly Dictionary<string, Page> pageCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<NavigationRequest> backStack = new();
    private readonly long paneOpenCallbackToken;
    private bool isUpdatingSelection;
    private string? currentDestination;
    private object? currentParameter;

    public MainPage()
    {
        pageFactories = new Dictionary<string, Func<Page>>(StringComparer.OrdinalIgnoreCase)
        {
            ["dashboard"] = () => new DashboardPage(),
            ["library"] = () => new LibraryPage(),
            ["jobs"] = () => new JobsPage(),
            ["settings"] = () => new SettingsPage(),
        };

        InitializeComponent();
        ApplyLocalizedShellText();
        UpdateTitleBarBranding();
        UpdateTitleBarContext("dashboard");
        paneOpenCallbackToken = RootNavigationView.RegisterPropertyChangedCallback(
            NavigationView.IsPaneOpenProperty,
            RootNavigationView_IsPaneOpenChanged);
        ActualThemeChanged += MainPage_ActualThemeChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        NavigationCoordinator.NavigationRequested += NavigationCoordinator_NavigationRequested;
        NavigationCoordinator.BackRequested += NavigationCoordinator_BackRequested;

        if (currentDestination is null)
        {
            var initialRequest = GetInitialNavigationRequest();
            await ShowPageAsync(initialRequest, clearBackStack: true);
        }

        UpdateShellVisualState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        NavigationCoordinator.NavigationRequested -= NavigationCoordinator_NavigationRequested;
        NavigationCoordinator.BackRequested -= NavigationCoordinator_BackRequested;
        RootNavigationView.UnregisterPropertyChangedCallback(
            NavigationView.IsPaneOpenProperty,
            paneOpenCallbackToken);
        ActualThemeChanged -= MainPage_ActualThemeChanged;
    }

    private void RootNavigationView_IsPaneOpenChanged(DependencyObject sender, DependencyProperty dp)
    {
        UpdateShellVisualState();
    }

    private async void RootNavigationView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (isUpdatingSelection)
        {
            return;
        }

        if (args.SelectedItemContainer is NavigationViewItem item && item.Tag is string tag)
        {
            await ShowPageAsync(new NavigationRequest(tag, null, false), clearBackStack: true);
        }
    }

    private async void RootNavigationView_BackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
    {
        await GoBackAsync();
    }

    private async void NavigationCoordinator_NavigationRequested(object? sender, NavigationRequest request)
    {
        await ShowPageAsync(request, clearBackStack: false);
    }

    private async void NavigationCoordinator_BackRequested(object? sender, EventArgs e)
    {
        await GoBackAsync();
    }

    private async Task GoBackAsync()
    {
        if (backStack.Count == 0)
        {
            RootNavigationView.IsBackEnabled = false;
            return;
        }

        var previous = backStack.Pop();
        await ShowPageAsync(previous, clearBackStack: false, updateBackStack: false);
    }

    private async Task ShowPageAsync(
        NavigationRequest request,
        bool clearBackStack,
        bool updateBackStack = true)
    {
        if (clearBackStack)
        {
            backStack.Clear();
        }
        else if (updateBackStack && request.AddToBackStack && !string.IsNullOrWhiteSpace(currentDestination))
        {
            backStack.Push(new NavigationRequest(currentDestination!, currentParameter, false));
        }

        var page = await CreatePageAsync(request.Destination, request.Parameter);
        ContentHost.Content = page;
        currentDestination = request.Destination;
        currentParameter = request.Parameter;
        RootNavigationView.Header = null;

        var selectedTag = string.Equals(request.Destination, "title-details", StringComparison.OrdinalIgnoreCase)
            ? "library"
            : request.Destination;

        SetSelectedNavigationItem(selectedTag);
        UpdateTitleBarContext(selectedTag);
        RootNavigationView.IsBackEnabled = backStack.Count > 0;
    }

    private async Task<Page> CreatePageAsync(string destination, object? parameter)
    {
        if (string.Equals(destination, "title-details", StringComparison.OrdinalIgnoreCase))
        {
            var page = new TitleDetailsPage();
            if (parameter is string titleId && !string.IsNullOrWhiteSpace(titleId))
            {
                await page.LoadTitleAsync(titleId);
            }

            return page;
        }

        if (pageCache.TryGetValue(destination, out var cachedPage))
        {
            return cachedPage;
        }

        var factory = pageFactories.TryGetValue(destination, out var createPage)
            ? createPage
            : pageFactories["dashboard"];

        var pageInstance = factory();
        pageCache[destination] = pageInstance;
        return pageInstance;
    }

    private static NavigationRequest GetInitialNavigationRequest()
    {
        var destination = Environment.GetEnvironmentVariable(StartPageEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(destination))
        {
            return new NavigationRequest("dashboard", null, false);
        }

        var parameter = Environment.GetEnvironmentVariable(StartPageParameterEnvironmentVariable);
        return new NavigationRequest(destination, string.IsNullOrWhiteSpace(parameter) ? null : parameter, false);
    }

    public async Task RunAutomationScenarioIfRequestedAsync()
    {
        var scenario = Environment.GetEnvironmentVariable(AutomationScenarioEnvironmentVariable);
        if (!string.Equals(scenario, FullSmokeScenario, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(scenario, PrimeCurrentPageScenario, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            if (string.Equals(scenario, PrimeCurrentPageScenario, StringComparison.OrdinalIgnoreCase))
            {
                await PrimeCurrentPageForAutomationAsync();
            }
            else
            {
                await RunFullSmokeAutomationAsync();
            }

            await WriteAutomationResultAsync("passed", null);
        }
        catch (Exception exception)
        {
            await WriteAutomationResultAsync("failed", exception.ToString());
            throw;
        }
        finally
        {
            if (string.Equals(
                    Environment.GetEnvironmentVariable(AutomationExitAfterEnvironmentVariable),
                    "1",
                    StringComparison.OrdinalIgnoreCase))
            {
                await Task.Delay(500);
                Application.Current.Exit();
            }
        }
    }

    private async Task RunFullSmokeAutomationAsync()
    {
        var query = Environment.GetEnvironmentVariable(AutomationQueryEnvironmentVariable) ?? "matrix";
        var reviewKeyword = Environment.GetEnvironmentVariable(AutomationReviewKeywordEnvironmentVariable) ?? "red";

        await ShowPageAsync(new NavigationRequest("dashboard", null, false), clearBackStack: true);
        if (ContentHost.Content is DashboardPage dashboardPage)
        {
            await dashboardPage.RunAutomationScenarioAsync();
        }

        await Task.Delay(250);
        await ShowPageAsync(new NavigationRequest("library", null, false), clearBackStack: true);
        string? titleId = null;
        if (ContentHost.Content is LibraryPage libraryPage)
        {
            titleId = await libraryPage.RunAutomationScenarioAsync(query, reviewKeyword);
        }

        if (string.IsNullOrWhiteSpace(titleId))
        {
            throw new InvalidOperationException("Library automation did not produce an imported title id.");
        }

        await Task.Delay(250);
        await ShowPageAsync(new NavigationRequest("title-details", titleId, true), clearBackStack: false);
        if (ContentHost.Content is TitleDetailsPage titleDetailsPage)
        {
            await titleDetailsPage.RunAutomationScenarioAsync(reviewKeyword);
        }

        await Task.Delay(250);
        await ShowPageAsync(new NavigationRequest("jobs", null, false), clearBackStack: true);
        if (ContentHost.Content is JobsPage jobsPage)
        {
            await jobsPage.RunAutomationScenarioAsync();
        }

        await Task.Delay(250);
        await ShowPageAsync(new NavigationRequest("settings", null, false), clearBackStack: true);
        if (ContentHost.Content is SettingsPage settingsPage)
        {
            await settingsPage.RunAutomationScenarioAsync();
        }
    }

    private async Task PrimeCurrentPageForAutomationAsync()
    {
        var query = Environment.GetEnvironmentVariable(AutomationQueryEnvironmentVariable) ?? "matrix";
        var reviewKeyword = Environment.GetEnvironmentVariable(AutomationReviewKeywordEnvironmentVariable) ?? "red";
        var request = GetInitialNavigationRequest();

        await ShowPageAsync(request, clearBackStack: true);

        switch (ContentHost.Content)
        {
            case DashboardPage dashboardPage:
                await dashboardPage.RunAutomationScenarioAsync();
                break;
            case LibraryPage libraryPage:
                await libraryPage.RunAutomationScenarioAsync(query, reviewKeyword);
                break;
            case TitleDetailsPage titleDetailsPage:
                if (request.Parameter is not string titleId || string.IsNullOrWhiteSpace(titleId))
                {
                    throw new InvalidOperationException("Title details priming requires IMDB_AI_DESKTOP_START_PARAMETER to contain a title id.");
                }

                await titleDetailsPage.RunAutomationScenarioAsync(reviewKeyword);
                break;
            case JobsPage jobsPage:
                await jobsPage.RunAutomationScenarioAsync();
                break;
            case SettingsPage settingsPage:
                await settingsPage.RunAutomationScenarioAsync();
                break;
            default:
                throw new InvalidOperationException($"No automation priming is defined for destination '{request.Destination}'.");
        }
    }

    private static async Task WriteAutomationResultAsync(string status, string? error)
    {
        var resultPath = Environment.GetEnvironmentVariable(AutomationResultPathEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(resultPath))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(resultPath)!);
        var payload = $$"""
            {
              "status": "{{status}}",
              "error": {{(string.IsNullOrWhiteSpace(error) ? "null" : System.Text.Json.JsonSerializer.Serialize(error))}}
            }
            """;
        await File.WriteAllTextAsync(resultPath, payload);
    }

    private NavigationViewItem? FindNavigationItem(string tag)
    {
        return RootNavigationView.MenuItems
            .OfType<NavigationViewItem>()
            .Concat(RootNavigationView.FooterMenuItems.OfType<NavigationViewItem>())
            .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase));
    }

    private void SetSelectedNavigationItem(string tag)
    {
        if (FindNavigationItem(tag) is not NavigationViewItem item ||
            ReferenceEquals(RootNavigationView.SelectedItem, item))
        {
            return;
        }

        isUpdatingSelection = true;
        try
        {
            RootNavigationView.SelectedItem = item;
        }
        finally
        {
            isUpdatingSelection = false;
        }
    }

    private void RootNavigationView_DisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
    {
        UpdateShellVisualState();
    }

    private void UpdateShellVisualState()
    {
        if (PaneGuidanceCard is null || ContentHostContainer is null)
        {
            return;
        }

        PaneGuidanceCard.Visibility = RootNavigationView.DisplayMode == NavigationViewDisplayMode.Expanded &&
            RootNavigationView.IsPaneOpen
            ? Visibility.Visible
            : Visibility.Collapsed;

        ContentHostContainer.Padding = RootNavigationView.DisplayMode switch
        {
            NavigationViewDisplayMode.Minimal => new Thickness(0, 56, 0, 0),
            NavigationViewDisplayMode.Compact => new Thickness(0, 12, 0, 0),
            _ => new Thickness(0)
        };
    }

    private void ApplyLocalizedShellText()
    {
        RootNavigationView.PaneTitle = AppText.Get("MainPage.PaneTitle");
        UpdateTitleBarBranding();

        if (FindNavigationItem("dashboard") is { } dashboardItem)
        {
            dashboardItem.Content = AppText.Get("MainPage.Dashboard");
        }

        if (FindNavigationItem("library") is { } libraryItem)
        {
            libraryItem.Content = AppText.Get("MainPage.Library");
        }

        if (FindNavigationItem("jobs") is { } jobsItem)
        {
            jobsItem.Content = AppText.Get("MainPage.Jobs");
        }

        if (FindNavigationItem("settings") is { } settingsItem)
        {
            settingsItem.Content = AppText.Get("MainPage.Settings");
        }

        if (PaneGuidanceCard.Child is TextBlock guidanceText)
        {
            guidanceText.Text = AppText.Get("MainPage.PaneGuidance");
        }

        UpdateTitleBarContext(currentDestination ?? "dashboard");
    }

    public UIElement GetWindowTitleBarElement()
        => WindowTitleBarDragRegion;

    public void UpdateWindowTitleBarInsets(double leftInset, double rightInset)
    {
        WindowTitleBarLeftInset.Width = leftInset;
        WindowTitleBarRightInset.Width = rightInset;
    }

    public void SetWindowActiveState(bool isActive)
    {
        WindowTitleBarHost.Opacity = isActive ? 0.98 : 0.84;
    }

    private void MainPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        UpdateTitleBarBranding();
    }

    private void UpdateTitleBarBranding()
    {
        var useLightBrand = ActualTheme == ElementTheme.Light ||
            (ActualTheme == ElementTheme.Default &&
             Application.Current.RequestedTheme == ApplicationTheme.Light);
        var asset = useLightBrand
            ? "ms-appx:///Assets/BrandWordmark.Light.png"
            : "ms-appx:///Assets/BrandWordmark.Dark.png";
        TitleBarWordmarkImage.Source = new BitmapImage(new Uri(asset));
    }

    private void UpdateTitleBarContext(string destination)
    {
        var context = destination.ToLowerInvariant() switch
        {
            "library" => AppText.Get("MainPage.Library"),
            "jobs" => AppText.Get("MainPage.Jobs"),
            "settings" => AppText.Get("MainPage.Settings"),
            _ => AppText.Get("MainPage.Dashboard"),
        };

        TitleBarContextText.Text = context;
        var showContext = !string.IsNullOrWhiteSpace(context);
        TitleBarContextText.Visibility = showContext ? Visibility.Visible : Visibility.Collapsed;
        TitleBarDivider.Visibility = showContext ? Visibility.Visible : Visibility.Collapsed;
    }
}
