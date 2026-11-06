// wiki: diarization#worker-scaffold
using Microsoft.Extensions.Options;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Diar;
using SharpAudio.Core.Worker;
using SharpAudio.Worker.Diar.Services;

// Default port is the diarization range, distinct from the other task ranges.
var arguments = WorkerArguments.Parse(args, defaultPort: 50351, defaultIdleSeconds: 60);

await WorkerHost.RunAsync<WorkerDiarService>(
    arguments,
    logPrefix: "Worker.Diar",
    configureServices: services =>
    {
        services.AddSingleton<IDiarModelCatalog, DiarModelCatalog>();
        services.AddSingleton<IDiarEnginePool, DiarEnginePool>();
        services.AddSingleton<DiarWorkerHandler>(sp => new DiarWorkerHandler(
            sp.GetRequiredService<IDiarModelCatalog>(),
            sp.GetRequiredService<IDiarEnginePool>(),
            sp.GetRequiredService<IOptions<DiarWorkerOptions>>().Value));
        services.AddSingleton<WorkerDiarService>();
    },
    configureOptions: (services, configuration) =>
        services.AddOptions<DiarWorkerOptions>().Bind(configuration.GetSection(DiarWorkerOptions.SectionName)));
