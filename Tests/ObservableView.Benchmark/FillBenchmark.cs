using BenchmarkDotNet.Attributes;
using ObservableView.Benchmark.TestData;

namespace ObservableView.Benchmark
{
    /// <summary>
    /// Fills a bound, empty view: item by item, and page by page as infinite scrolling does.
    /// </summary>
    [Config(typeof(VersionComparisonConfig))]
    public class FillBenchmark
    {
        private List<Shop> shops = null!;
        private List<List<Shop>> pages = null!;

        [Params(100, 1_000)]
        public int Count { get; set; }

        [GlobalSetup]
        public void Setup()
        {
            this.shops = Shops.Create(this.Count);
            this.pages = this.shops
                .OrderBy(s => s.Level).ThenBy(s => s.Title)
                .Chunk(Shops.PageSize)
                .Select(p => p.ToList())
                .ToList();
        }

        [Benchmark(Description = "Add shops one by one")]
        public BindingSimulator AddOneByOne()
        {
            var source = new PagedCollection<Shop>(Array.Empty<Shop>());
            var binding = new BindingSimulator(Shops.CreateObservableView(source));
            foreach (var shop in this.shops)
            {
                source.Add(shop);
            }

            return binding;
        }

        [Benchmark(Description = "Load pages of 20")]
        public BindingSimulator LoadPages()
        {
            var source = new PagedCollection<Shop>(Array.Empty<Shop>());
            var binding = new BindingSimulator(Shops.CreateObservableView(source));
            foreach (var page in this.pages)
            {
                source.AddRange(page);
            }

            return binding;
        }
    }
}
