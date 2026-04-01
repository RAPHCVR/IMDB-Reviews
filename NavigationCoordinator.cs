namespace ImdbAiDesktop;

public sealed record NavigationRequest(string Destination, object? Parameter = null, bool AddToBackStack = true);

public static class NavigationCoordinator
{
    public static event EventHandler<NavigationRequest>? NavigationRequested;
    public static event EventHandler? BackRequested;

    public static void Navigate(string destination, object? parameter = null, bool addToBackStack = true)
    {
        NavigationRequested?.Invoke(null, new NavigationRequest(destination, parameter, addToBackStack));
    }

    public static void GoBack()
    {
        BackRequested?.Invoke(null, EventArgs.Empty);
    }
}
