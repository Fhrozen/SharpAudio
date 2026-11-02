// wiki: testing#unit-tests
using SharpAudio.Core.Services;
using SharpAudio.Core.Worker;

/// <summary>
/// The report-only seam in <see cref="WorkerServiceBase.BuildHealthCheck"/>: a service that runs its
/// engines through a shared pool rather than the base's single-active pool can still name the model in
/// use. Asserted that the provider wins over the pool, and that a provider does not make the base report
/// a model it never loaded.
/// </summary>
public sealed class WorkerServiceBaseTests
{
    private static IdleMonitor NewMonitor() => new(TimeSpan.FromMinutes(5), () => { });

    [Fact]
    public void Health_check_reports_the_single_active_pool_when_no_provider_is_given()
    {
        using var baseService = new WorkerServiceBase(NewMonitor());
        baseService.Engines.GetOrCreate("whisper", "whisper:large", () => new object());

        Assert.Equal("whisper:large", baseService.BuildHealthCheck().ModelLoaded);
    }

    [Fact]
    public void A_report_only_provider_names_the_model_a_shared_pool_owns()
    {
        using var baseService = new WorkerServiceBase(NewMonitor(), () => "stable-audio:stable-audio-3-small-music");

        // The base never loaded an engine, so without the provider it would report "none".
        Assert.Null(baseService.Engines.LoadedModelKey);
        Assert.Equal("stable-audio:stable-audio-3-small-music", baseService.BuildHealthCheck().ModelLoaded);
    }

    [Fact]
    public void A_provider_that_has_not_resolved_a_model_yet_falls_back_to_the_pool()
    {
        using var baseService = new WorkerServiceBase(NewMonitor(), () => null);

        Assert.Equal("none", baseService.BuildHealthCheck().ModelLoaded);
    }
}
