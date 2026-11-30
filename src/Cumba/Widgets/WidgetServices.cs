namespace Cumba.Widgets;

/// <summary>
/// The app-wide services widgets use (a timer that keeps counting while the panel is shut,
/// the clipboard history, the agents). The app creates each once at start; widgets ask for
/// them by type.
/// </summary>
internal sealed class WidgetServices
{
    private readonly Dictionary<Type, object> services = [];

    public T Add<T>(T service) where T : class
    {
        services[typeof(T)] = service;
        return service;
    }

    public T Get<T>() where T : class => (T)services[typeof(T)];

    public T? Find<T>() where T : class => services.TryGetValue(typeof(T), out var service) ? (T)service : null;
}
