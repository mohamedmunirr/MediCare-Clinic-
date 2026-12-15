using Microsoft.Extensions.Options;

namespace MediCare.Tests.Helpers;

// Owner: Natalie. IOptionsMonitor with one fixed value, for building handlers and services by hand in tests.
public sealed class StaticOptionsMonitor<T> : IOptionsMonitor<T> where T : class
{
    public StaticOptionsMonitor(T value) => CurrentValue = value;
    public T CurrentValue { get; }
    public T Get(string? name) => CurrentValue;
    public IDisposable? OnChange(Action<T, string?> listener) => null;
}
