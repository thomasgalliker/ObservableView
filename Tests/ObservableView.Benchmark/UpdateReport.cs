using System.Reflection;
using ObservableView.Benchmark.TestData;
using ObservableView.Sorting;

namespace ObservableView.Benchmark
{
    /// <summary>
    /// Prints, for typical changes, what a bound list has to do (notifications, rebinding, items processed again)
    /// and how much memory an ObservableView with bound View and Groups holds.
    /// Run it once per version, e.g. <c>dotnet run -c Release -- --updates</c> and
    /// <c>dotnet run -c Release -p:ObservableViewPackageVersion=3.1.27-pre -- --updates</c>.
    /// </summary>
    public static class UpdateReport
    {
        public const string Argument = "--updates";

        private const int Count = 1_000;
        private const int MemoryCount = 10_000;

        public static void Print()
        {
            var version = typeof(ObservableView<>).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            Console.WriteLine($"ObservableView {version}: {Count} shops, sorted and grouped, View and Groups bound");
            Console.WriteLine();
            Console.WriteLine("| Change | PropertyChanged | New instances | Resets | Item notifications | Items processed again |");
            Console.WriteLine("|---|---:|---:|---:|---:|---:|");

            PrintRow("Load a page of 20", (source, _, _, _) => source.AddRange(Shops.CreatePage()));
            PrintRow("Add a shop", (source, _, _, _) => source.Add(new Shop("Shop 000500a", "Level 3")));
            PrintRow("Remove a shop", (source, _, _, _) => source.RemoveAt(Count / 2));
            PrintRow("Change a tracked property that affects nothing", (_, _, _, shop) => shop.IsFavorite = true);
            PrintRow("Change a tracked sort key", (_, _, _, shop) => shop.Title = "Shop 000000a");
            PrintRow("Search (bindings re-read after the delay)", (_, view, binding, _) =>
            {
                view.Search("00012");
                binding.Reread();
            });
            PrintRow("Reverse the sort order", (_, view, _, _) => view.AddOrderSpecification(s => s.Title, OrderDirection.Descending));
            PrintRow("Refresh without changes", (_, view, _, _) => view.Refresh());
            PrintRow("Read View and Groups again", (_, _, binding, _) => binding.Reread());

            Console.WriteLine();
            PrintRetainedMemory();
        }

        private static void PrintRow(string change, Action<PagedCollection<Shop>, ObservableView<Shop>, BindingSimulator, Shop> action)
        {
            var shops = Shops.Create(Count);
            var source = new PagedCollection<Shop>(shops);
            var observableView = Shops.CreateObservableView(source);
            observableView.ItemPropertyChanged += (_, _) => { };
            var binding = new BindingSimulator(observableView);
            binding.ResetCounters();

            action(source, observableView, binding, shops[Count / 2]);

            Console.WriteLine($"| {change} | {binding.PropertyChangedCount} | {binding.NewInstanceCount} | {binding.ResetCount} | " +
                              $"{binding.ItemNotificationCount} | {binding.ItemsProcessedCount} |");
        }

        private static void PrintRetainedMemory()
        {
            var source = new PagedCollection<Shop>(Shops.Create(MemoryCount));

            var before = GC.GetTotalMemory(forceFullCollection: true);
            var observableView = Shops.CreateObservableView(source);
            var binding = new BindingSimulator(observableView);
            var after = GC.GetTotalMemory(forceFullCollection: true);

            Console.WriteLine($"Memory held by an ObservableView over {MemoryCount} shops, with View and Groups bound: {(after - before) / 1024} KB");
            GC.KeepAlive(binding);
        }
    }
}
