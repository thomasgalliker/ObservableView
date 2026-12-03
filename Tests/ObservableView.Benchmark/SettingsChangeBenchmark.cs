using BenchmarkDotNet.Attributes;
using ObservableView.Benchmark.TestData;
using ObservableView.Sorting;

namespace ObservableView.Benchmark
{
    /// <summary>
    /// Search, sort order changes and <see cref="ObservableView{T}.Refresh"/> while View and Groups are bound,
    /// and reading them without any change.
    /// </summary>
    [Config(typeof(VersionComparisonConfig))]
    public class SettingsChangeBenchmark
    {
        private ObservableView<Shop> observableView = null!;
        private BindingSimulator binding = null!;

        [Params(1_000, 10_000)]
        public int Count { get; set; }

        [GlobalSetup]
        public void Setup()
        {
            this.observableView = Shops.CreateObservableView(new PagedCollection<Shop>(Shops.Create(this.Count)));
            this.binding = new BindingSimulator(this.observableView);
        }

        [Benchmark(Description = "Search and clear the search")]
        public void SearchAndClear()
        {
            this.observableView.Search("00012");
            this.binding.Reread();
            this.observableView.Search(string.Empty);
            this.binding.Reread();
        }

        [Benchmark(Description = "Reverse the sort order and back")]
        public void ReverseSortOrderAndBack()
        {
            this.observableView.AddOrderSpecification(s => s.Title, OrderDirection.Descending);
            this.observableView.AddOrderSpecification(s => s.Title, OrderDirection.Ascending);
        }

        [Benchmark(Description = "Refresh without changes")]
        public void RefreshWithoutChanges()
        {
            this.observableView.Refresh();
        }

        [Benchmark(Description = "Read View and Groups")]
        public int ReadViewAndGroups()
        {
            var count = this.observableView.View.Count;
            foreach (var group in this.observableView.Groups)
            {
                count += group.Count;
            }

            return count;
        }
    }
}
