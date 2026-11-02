// wiki: music#worker-scaffold
using Microsoft.Extensions.Options;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Music;
using SharpAudio.Core.Worker;
using SharpAudio.Worker.Music.Services;

// Default port is the music range, distinct from TTS's 50051+ and ASR's 50151+.
var arguments = WorkerArguments.Parse(args, defaultPort: 50251, defaultIdleSeconds: 60);

await WorkerHost.RunAsync<WorkerMusicService>(
    arguments,
    logPrefix: "Worker.Music",
    configureServices: services =>
    {
        services.AddSingleton<IMusicModelCatalog, MusicModelCatalog>();
        services.AddSingleton<IMusicEnginePool, MusicEnginePool>();
        services.AddSingleton<MusicGenerator>(sp => new MusicGenerator(
            sp.GetRequiredService<IMusicEnginePool>(),
            sp.GetRequiredService<IOptions<MusicWorkerOptions>>().Value));
        services.AddSingleton<MusicWorkerHandler>(sp => new MusicWorkerHandler(
            sp.GetRequiredService<IMusicModelCatalog>(),
            sp.GetRequiredService<MusicGenerator>(),
            sp.GetRequiredService<IOptions<MusicWorkerOptions>>().Value));
        services.AddSingleton<WorkerMusicService>();
    },
    configureOptions: (services, configuration) =>
        services.AddOptions<MusicWorkerOptions>().Bind(configuration.GetSection(MusicWorkerOptions.SectionName)));
