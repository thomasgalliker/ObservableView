using BenchmarkDotNet.Attributes;
using ObservableView.Benchmark.TestData;
using ObservableView.Sorting;

namespace ObservableView.Benchmark
{
    /// <summary>
    /// Changes of the source collection while View and Groups are bound. Each benchmark undoes its change,
    /// so every invocation starts from the same state.
    /// </summary>
    [Config(typeof(VersionComparisonConfig))]
    public class SourceChangeBenchmark
    {
        private PagedCollection<Shop> source = null!;
        private ObservableView<Shop> observableView = null!;
        private BindingSimulator binding = null!;
        private PagedCollection<Shop> levelSortedSource = null!;
        private List<Shop> page = null!;
        private Shop shop = null!;
        private Shop otherShop = null!;

        [Params(1_000, 10_000)]
        public int Count { get; set; }

        [GlobalSetup]
        public void Setup()
        {
            this.source = new PagedCollection<Shop>(Shops.Create(this.Count));
            this.observableView = Shops.CreateObservableView(this.source);
            this.binding = new BindingSimulator(this.observableView);
            this.page = Shops.CreatePage();

            // Sorted by level only: many shops share a sort key, as e.g. patents with the same end date do.
            this.levelSortedSource = new PagedCollection<Shop>(Shops.Create(this.Count));
            var levelSortedView = Shops.CreateObservableView(this.levelSortedSource);
            levelSortedView.ClearOrderSpecifications();
            levelSortedView.AddOrderSpecification(s => s.Level, OrderDirection.Ascending);
            _ = new BindingSimulator(levelSortedView); // Stays subscribed to the view.

            this.shop = new Shop("Shop 000500a", "Level 3");
            this.otherShop = new Shop("Shop 000700a", "Level 5");
        }

        [Benchmark(Description = "Load a page of 20 and remove it")]
        public void LoadPageAndRemoveIt()
        {
            this.source.AddRange(this.page);
            this.source.RemoveRange(this.Count, this.page.Count);
        }

        [Benchmark(Description = "Load a page of 20 with equal sort keys and remove it")]
        public void LoadPageWithEqualSortKeysAndRemoveIt()
        {
            this.levelSortedSource.AddRange(this.page);
            this.levelSortedSource.RemoveRange(this.Count, this.page.Count);
        }

        [Benchmark(Description = "Add a shop and remove it")]
        public void AddShopAndRemoveIt()
        {
            this.source.Add(this.shop);
            this.source.RemoveAt(this.Count);
        }

        [Benchmark(Description = "Replace a shop and put it back")]
        public void ReplaceShopAndPutItBack()
        {
            var index = this.Count / 2;
            var original = this.source[index];
            this.source[index] = this.otherShop;
            this.source[index] = original;
        }
    }
}
