using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Jobs;

namespace ObservableView.Benchmark
{
    /// <summary>
    /// Runs every benchmark twice: against the published <see cref="BaselinePackageVersion"/> package (the baseline)
    /// and against the ObservableView project in this repository.
    /// </summary>
    public sealed class VersionComparisonConfig : ManualConfig
    {
        public const string BaselinePackageVersion = "3.1.27-pre";

        public VersionComparisonConfig()
        {
            var baselineJob = Job.ShortRun
                .WithArguments(new Argument[] { new MsBuildArgument($"/p:ObservableViewPackageVersion={BaselinePackageVersion}") })
                .WithId(BaselinePackageVersion)
                .AsBaseline();

            this.AddJob(baselineJob);
            this.AddJob(Job.ShortRun.WithId("Current"));
            this.AddDiagnoser(MemoryDiagnoser.Default);
        }
    }
}
