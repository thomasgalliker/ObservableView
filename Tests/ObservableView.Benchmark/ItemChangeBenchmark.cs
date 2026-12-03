using BenchmarkDotNet.Attributes;
using ObservableView.Benchmark.TestData;

namespace ObservableView.Benchmark
{
    /// <summary>
    /// Property changes of items tracked via <see cref="ObservableView{T}.ItemPropertyChanged"/> while View and Groups are bound.
    /// </summary>
    [Config(typeof(VersionComparisonConfig))]
    public class ItemChangeBenchmark
    {
        private ObservableView<Shop> observableView = null!;
        private BindingSimulator binding = null!;
        private Shop shop = null!;
        private string originalTitle = null!;

        [Params(1_000, 10_000)]
        public int Count { get; set; }

        [GlobalSetup]
        public void Setup()
        {
            var shops = Shops.Create(this.Count);
            this.observableView = Shops.CreateObservableView(new PagedCollection<Shop>(shops));
            this.observableView.ItemPropertyChanged += (_, _) => { };
            this.binding = new BindingSimulator(this.observableView);
            this.shop = shops[this.Count / 2];
            this.originalTitle = this.shop.Title;
        }

        [Benchmark(Description = "Change a property that affects nothing")]
        public void ChangeUnrelatedProperty()
        {
            this.shop.IsFavorite = !this.shop.IsFavorite;
        }

        [Benchmark(Description = "Change a sort key and back")]
        public void ChangeSortKeyAndBack()
        {
            this.shop.Title = "Shop 000000a";
            this.shop.Title = this.originalTitle;
        }
    }
}
