using ObservableView.Filtering;

namespace ObservableView.Tests.TestHelpers
{
    /// <summary>
    /// Applies random changes to an <see cref="ObservableView{T}"/> - to its source, to tracked items and to its search,
    /// filter, sort and grouping settings - and compares <see cref="ObservableView{T}.View"/> and <see cref="ObservableView{T}.Groups"/>
    /// with a newly created view with the same settings, and with replicas rebuilt from their CollectionChanged events.
    /// Small value ranges make ties in the sort order, duplicates and empty groups common.
    /// </summary>
    internal sealed class RandomViewChanges
    {
        private static readonly string[] Models = { "AB", "BC", "CA", "D" };
        private static readonly CarBrand[] Brands = { CarBrand.Audi, CarBrand.BMW, CarBrand.VW };
        private static readonly string[] SearchTexts = { string.Empty, "A", "B", "x", " " };
        private static readonly Func<CarViewModel, object?>?[] GroupKeys = { null, c => c.Brand.ToString(), c => c.Model };

        private readonly Random random;
        private readonly ObservableView<CarViewModel> observableView;
        private readonly CollectionReplica<CarViewModel> viewReplica;
        private readonly ObservableCollection<Grouping<CarViewModel>> groups;
        private readonly CollectionReplica<Grouping<CarViewModel>> groupsReplica;
        private readonly Dictionary<Grouping<CarViewModel>, CollectionReplica<CarViewModel>> groupItemReplicas = new();
        private readonly List<string> changeLog = new();
        private readonly FilterEventHandler<CarViewModel> filter = (_, e) => e.IsAllowed = e.Item.Model != "D";
        private RangeObservableCollection<CarViewModel> source;
        private bool isFiltered;
        private int orderOption;
        private int groupKeyOption;
        private string searchText = string.Empty;

        public RandomViewChanges(int seed)
        {
            this.random = new Random(seed);
            this.source = new RangeObservableCollection<CarViewModel>(this.NewCars(10));
            this.observableView = this.CreateObservableView(this.source);
            this.observableView.ItemPropertyChanged += (_, _) => { };

            this.viewReplica = new CollectionReplica<CarViewModel>(this.observableView.View);
            this.groups = (ObservableCollection<Grouping<CarViewModel>>)this.observableView.Groups;
            this.groupsReplica = new CollectionReplica<Grouping<CarViewModel>>(this.groups);
            this.groups.CollectionChanged += (_, _) => this.ReplicateNewGroups();
            this.ReplicateNewGroups();
        }

        /// <summary>
        /// Applies one to three random changes without reading <see cref="ObservableView{T}.View"/> or <see cref="ObservableView{T}.Groups"/> in between.
        /// </summary>
        public void ApplyRandomChanges()
        {
            var count = this.random.Next(1, 4);
            for (var i = 0; i < count; i++)
            {
                this.changeLog.Add(this.ApplyRandomChange());
            }
        }

        /// <summary>
        /// Reads <see cref="ObservableView{T}.View"/> and <see cref="ObservableView{T}.Groups"/> and returns how they differ from
        /// a full recalculation or from the replicas, or <c>null</c> if they don't.
        /// </summary>
        public string? FindMismatch()
        {
            var expected = this.CreateObservableView(new ObservableCollection<CarViewModel>(this.source));
            var expectedGroups = expected.Groups.Select(g => (g.Key, Items: g.ToList())).ToList();
            var actualView = this.observableView.View;
            var actualGroups = this.observableView.Groups.ToList();

            var mismatch =
                Compare("View", actualView, expected.View) ??
                Compare("View replica", this.viewReplica.Items, actualView) ??
                Compare("Group keys", actualGroups.Select(g => g.Key), expectedGroups.Select(g => g.Key)) ??
                Compare("Groups replica", this.groupsReplica.Items, actualGroups) ??
                actualGroups.Select((g, i) =>
                        Compare($"Group {g.Key}", g, expectedGroups[i].Items) ??
                        Compare($"Group {g.Key} replica", this.groupItemReplicas[g].Items, g))
                    .FirstOrDefault(m => m != null);

            return mismatch == null ? null : $"{mismatch} after: {string.Join(", ", this.changeLog.TakeLast(12))}";
        }

        private string ApplyRandomChange()
        {
            var count = this.source.Count;
            switch (this.random.Next(100))
            {
                case < 20:
                    this.source.Add(this.NewCar());
                    return "Add";
                case < 30:
                    this.source.AddRange(this.NewCars(this.random.Next(1, 6)));
                    return "AddRange";
                case < 42:
                    this.source.Insert(this.random.Next(count + 1), this.NewCar());
                    return "Insert";
                case < 54 when count > 0:
                    this.source.RemoveAt(this.random.Next(count));
                    return "RemoveAt";
                case < 58 when count > 0:
                    this.source[this.random.Next(count)] = this.NewCar();
                    return "Replace";
                case < 63 when count > 1:
                    this.source.Move(this.random.Next(count), this.random.Next(count));
                    return "Move";
                case < 78 when count > 0:
                    return this.ChangeRandomItem();
                case < 81 when count > 0:
                    this.source.Insert(this.random.Next(count + 1), this.source[this.random.Next(count)]);
                    return "InsertDuplicate";
                default:
                    return this.ChangeRandomSetting();
            }
        }

        private string ChangeRandomItem()
        {
            var car = this.source[this.random.Next(this.source.Count)];
            if (this.random.Next(2) == 0)
            {
                car.Model = Models[this.random.Next(Models.Length)];
                return "ChangeModel";
            }

            car.Brand = Brands[this.random.Next(Brands.Length)];
            return "ChangeBrand";
        }

        private string ChangeRandomSetting()
        {
            switch (this.random.Next(6))
            {
                case 0:
                    this.isFiltered = !this.isFiltered;
                    this.ApplyFilter(this.observableView, this.isFiltered);
                    return "ToggleFilter";
                case 1:
                    this.orderOption = this.random.Next(5);
                    ApplyOrder(this.observableView, this.orderOption);
                    return $"Order{this.orderOption}";
                case 2:
                    this.groupKeyOption = this.random.Next(GroupKeys.Length);
                    this.observableView.GroupKey = GroupKeys[this.groupKeyOption];
                    return $"GroupKey{this.groupKeyOption}";
                case 3:
                    this.searchText = SearchTexts[this.random.Next(SearchTexts.Length)];
                    this.observableView.Search(this.searchText);
                    return $"Search'{this.searchText}'";
                case 4:
                    this.source = new RangeObservableCollection<CarViewModel>(this.NewCars(this.random.Next(8)));
                    this.observableView.Source = this.source;
                    return "ReplaceSource";
                default:
                    this.source.Clear();
                    return "Clear";
            }
        }

        private ObservableView<CarViewModel> CreateObservableView(ObservableCollection<CarViewModel> cars)
        {
            var observableCarsView = new ObservableView<CarViewModel>(cars);
            observableCarsView.SearchSpecification.Add(c => c.Model);
            this.ApplyFilter(observableCarsView, this.isFiltered);
            ApplyOrder(observableCarsView, this.orderOption);
            observableCarsView.GroupKey = GroupKeys[this.groupKeyOption];
            if (this.searchText.Length > 0)
            {
                observableCarsView.Search(this.searchText);
            }

            return observableCarsView;
        }

        private void ApplyFilter(ObservableView<CarViewModel> observableCarsView, bool isFiltered)
        {
            if (isFiltered)
            {
                observableCarsView.FilterHandler += this.filter;
            }
            else
            {
                observableCarsView.FilterHandler -= this.filter;
            }
        }

        private static void ApplyOrder(ObservableView<CarViewModel> observableCarsView, int orderOption)
        {
            observableCarsView.ClearOrderSpecifications();
            switch (orderOption)
            {
                case 1:
                    observableCarsView.AddOrderSpecification(c => c.Model, OrderDirection.Ascending);
                    break;
                case 2:
                    observableCarsView.AddOrderSpecification(c => c.Model, OrderDirection.Descending);
                    break;
                case 3:
                    observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Ascending);
                    observableCarsView.AddOrderSpecification(c => c.Model, OrderDirection.Descending);
                    break;
                case 4:
                    observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Descending);
                    break;
            }
        }

        private void ReplicateNewGroups()
        {
            // Not via ObservableView.Groups: reading it during a reset of the groups would regroup.
            foreach (var group in this.groups)
            {
                if (!this.groupItemReplicas.ContainsKey(group))
                {
                    this.groupItemReplicas.Add(group, new CollectionReplica<CarViewModel>(group));
                }
            }
        }

        private CarViewModel NewCar()
        {
            return new CarViewModel(Brands[this.random.Next(Brands.Length)], Models[this.random.Next(Models.Length)]);
        }

        private List<CarViewModel> NewCars(int count)
        {
            return Enumerable.Range(0, count).Select(_ => this.NewCar()).ToList();
        }

        private static string? Compare<TItem>(string name, IEnumerable<TItem> actual, IEnumerable<TItem> expected)
        {
            var actualItems = actual.ToList();
            var expectedItems = expected.ToList();
            var isEqual = actualItems.Count == expectedItems.Count &&
                          actualItems.Zip(expectedItems, (a, e) => typeof(TItem) == typeof(string) ? Equals(a, e) : ReferenceEquals(a, e)).All(x => x);

            return isEqual ? null : $"{name} differs: actual [{Describe(actualItems)}], expected [{Describe(expectedItems)}]";
        }

        private static string Describe<TItem>(IEnumerable<TItem> items)
        {
            return string.Join(", ", items.Select(i => i is CarViewModel car ? $"{car.Brand}:{car.Model}#{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(car) % 1000}" : $"{i}"));
        }
    }
}
