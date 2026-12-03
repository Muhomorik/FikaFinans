using Autofac;

namespace FikaFinans.Infrastructure.DependencyInjection;

/// <summary>
/// Picks one keyed implementation per seam. Every backend is registered with
/// <c>.Keyed&lt;T&gt;(enumValue)</c>; the host's chosen key is then exposed as plain <typeparamref name="T"/>.
/// </summary>
public static class BackendRegistrationExtensions
{
    /// <summary>
    /// Exposes the implementation registered under <paramref name="key"/> as the plain
    /// <typeparamref name="T"/> service. Only the selected key is ever resolved.
    /// </summary>
    /// <typeparam name="T">The seam, e.g. <c>ILatestNavProvider</c>.</typeparam>
    /// <typeparam name="TKey">The backend enum, e.g. <see cref="YieldRaccoonSource"/>.</typeparam>
    /// <param name="builder">The container builder.</param>
    /// <param name="key">The host's backend for this seam.</param>
    public static void RegisterSelected<T, TKey>(this ContainerBuilder builder, TKey key)
        where T : notnull
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Register(c => c.ResolveKeyed<T>(key)).As<T>().SingleInstance();
    }
}
