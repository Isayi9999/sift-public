using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;
using Sift.Core.Services;

namespace Sift.Memory;

public static class MemoryServiceExtensions
{
    public static IServiceCollection AddSiftMemory(this IServiceCollection services)
    {
        services.AddSingleton<Poe2MemoryReader>();
        services.AddSingleton<IGameMemoryReader>(sp =>
            new PermissionedGameMemoryReader(
                sp.GetRequiredService<IMemoryReaderSettingsService>(),
                sp.GetRequiredService<Poe2MemoryReader>()));
        return services;
    }
}
