using ImdbAiDesktop.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using System.Runtime.Versioning;

namespace ImdbAiDesktop.Infrastructure;

[SupportedOSPlatform("windows")]
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddImdbAiDesktopInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<ILibraryRepository, SqliteLibraryRepository>();
        services.AddSingleton<IWorkerProcessHost, WorkerProcessHost>();
        services.AddSingleton<ISyncJobService, SyncJobService>();
        services.AddSingleton<ISearchService, SearchService>();
        services.AddSingleton<ITitleDetailsService, TitleDetailsService>();
        services.AddSingleton<IRetrievalService, RetrievalService>();
        services.AddSingleton(_ => new HttpClient());
        services.AddSingleton<NoOpLlmProvider>();
        services.AddSingleton<ILLMProvider, OpenAiLlmProvider>();
        return services;
    }
}
