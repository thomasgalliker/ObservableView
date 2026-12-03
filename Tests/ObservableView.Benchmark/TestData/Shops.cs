using System.Collections.ObjectModel;
using ObservableView.Grouping;
using ObservableView.Sorting;

namespace ObservableView.Benchmark.TestData
{
    /// <summary>
    /// Creates shops and the <see cref="ObservableView{T}"/> setup the benchmarks use:
    /// sorted by level and title, grouped by level, searchable by title (like a paged list in an app).
    /// </summary>
    public static class Shops
    {
        public const int LevelCount = 10;
        public const int PageSize = 20;

        /// <summary>
        /// Creates <paramref name="count"/> shops in random (but repeatable) order, spread over <see cref="LevelCount"/> levels.
        /// </summary>
        public static List<Shop> Create(int count)
        {
            var random = new Random(42);
            return Enumerable.Range(0, count)
                .Select(i => new Shop($"Shop {i:D6}", $"Level {i % LevelCount}"))
                .OrderBy(_ => random.Next())
                .ToList();
        }

        /// <summary>
        /// Creates a page of shops that sort after all shops from <see cref="Create"/>, as a next page from a server would.
        /// </summary>
        public static List<Shop> CreatePage()
        {
            return Enumerable.Range(0, PageSize)
                .Select(i => new Shop($"Shop Z{i:D6}", $"Level {LevelCount - 1}"))
                .ToList();
        }

        public static ObservableView<Shop> CreateObservableView(ObservableCollection<Shop> source)
        {
            var observableView = new ObservableView<Shop>(source)
            {
                GroupKey = s => s.Level,
                GroupKeyAlgorithm = new LevelGroupKeyAlgorithm(),

                // The delayed search notification would arrive on another thread in the middle of a benchmark;
                // BindingSimulator.Reread stands in for it.
                SearchInputDelay = TimeSpan.FromHours(1)
            };
            observableView.AddOrderSpecification(s => s.Level, OrderDirection.Ascending);
            observableView.AddOrderSpecification(s => s.Title, OrderDirection.Ascending);
            observableView.SearchSpecification.Add(s => s.Title);
            return observableView;
        }

        private sealed class LevelGroupKeyAlgorithm : GroupKeyAlgorithm<string>
        {
            public override string? GetGroupKey(string? value)
            {
                return value;
            }
        }
    }
}
