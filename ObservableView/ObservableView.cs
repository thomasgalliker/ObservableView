using System.Collections;
using ObservableView.Searching.Processors;
using ObservableView.Utils;

namespace ObservableView
{
    /// <summary>
    /// ObservableView is a class which adds sorting, filtering, searching and grouping
    /// on top of collections.
    /// <para>
    /// <see cref="View"/> and <see cref="Groups"/> are always the same collection instances. A change in <see cref="Source"/>,
    /// or of an item tracked via <see cref="ItemPropertyChanged"/>, is applied to them item by item within that call,
    /// so a bound list control keeps its scroll position.
    /// </para>
    /// <para>
    /// A new search text, filter, sort order or grouping, and <see cref="Refresh"/>, mark them as outdated and raise
    /// <see cref="INotifyPropertyChanged.PropertyChanged"/>; the next read of <see cref="View"/> or <see cref="Groups"/>
    /// recalculates them with a single Reset (none if the result is the same). A bound list does not necessarily start at the top
    /// after a Reset: MAUI's CollectionView keeps the first visible item in view (see its ItemsUpdatingScrollMode).
    /// Scroll the list to the top yourself if that is wanted, e.g. after a new sort order.
    /// Settings can therefore be changed in any order, as before.
    /// </para>
    /// <para>
    /// Threading works as with <see cref="ObservableCollection{T}"/>: while <see cref="View"/> or <see cref="Groups"/> is bound,
    /// change <see cref="Source"/> and the settings, and read <see cref="View"/> and <see cref="Groups"/>, on the UI thread.
    /// Apart from the recalculation after a settings change, reading them changes nothing.
    /// </para>
    /// </summary>
    [Preserve(AllMembers = true)]
    public class ObservableView<T> : BindableBase, IObservableView
    {
        /// <summary>
        /// Returned instead of a view index where an item occurs more than once and the right occurrence can't be told;
        /// the view is then marked as outdated and recalculated on its next read.
        /// </summary>
        private const int AmbiguousIndex = -2;

        private static readonly Func<T, bool> MatchAll = _ => true;
        private static readonly Func<T, bool> MatchNone = _ => false;

        private readonly object filterHandlerEventLock = new object();
        private readonly object itemPropertyChangedEventLock = new object();
        private readonly Dictionary<INotifyPropertyChanged, int> trackedItems = new Dictionary<INotifyPropertyChanged, int>();

        private readonly List<OrderSpecification<T>> orderSpecifications = new List<OrderSpecification<T>>();
        private readonly TaskDelayer searchTextThrottle = new TaskDelayer();
        private readonly ResettableObservableCollection<T> view = new ResettableObservableCollection<T>();
        private readonly GroupIndex<T> groupIndex = new GroupIndex<T>();
        private ObservableCollection<T> sourceCollection = new ObservableCollection<T>();
        private OrderComparer<T>? orderComparer;

        private bool viewStale = true;
        private bool groupsStale = true;
        private string? searchText;
        private Func<T, bool>? searchPredicate;
        private char[] searchTextDelimiters = { ' ' };
        private SearchLogic searchTextLogic = SearchLogic.Or;
        private FilterEventHandler<T>? filterHandler;
        private Func<T, object?>? groupKey;
        private IGroupKeyAlgorithm? groupKeyAlgorithm;
        private Func<string?, string?>? searchTextPreprocessor;
        private EventHandler<ItemPropertyChangedEventArgs<T>>? itemPropertyChanged;

        public ObservableView(ObservableCollection<T> collection)
        {
            this.Source = collection;

            this.SearchSpecification = new SearchSpecification<T>();
            this.InitializeSearchSpecificationFromSearchableAttributes();

            this.SearchSpecification.SearchSpecificationAdded += this.OnSearchSpecificationChanged;
            this.SearchSpecification.SearchSpecificationsCleared += this.OnSearchSpecificationsCleared;

            this.GroupKeyAlgorithm = new AlphaGroupKeyAlgorithm();

            this.SearchTextDelimiters = new[] { ' ' };
            this.SearchTextLogic = SearchLogic.Or;
        }

        private void InitializeSearchSpecificationFromSearchableAttributes()
        {
            var addMethod = ReflectionHelper<ISearchSpecification<T>>.GetMethod(source => source.Add<T>(null!, null!, null!))!;

            var searchableAttributes = GetSearchableAttributes();
            foreach (var propertyInfo in searchableAttributes)
            {
                var parameter = Expression.Parameter(typeof(T), "x");
                var property = Expression.Property(parameter, propertyInfo);
                var funcType = typeof(Func<,>).MakeGenericType(typeof(T), propertyInfo.PropertyType);
                var lambdaExpression = Expression.Lambda(funcType, property, parameter);

                addMethod.GetGenericMethodDefinition()
                    .MakeGenericMethod(propertyInfo.PropertyType)
                    .Invoke(this.SearchSpecification, new object[] { lambdaExpression, Array.Empty<IExpressionProcessor>(), null! });
            }
        }

        public ObservableView()
            : this(new ObservableCollection<T>())
        {
        }

        public ObservableView(IEnumerable<T> source)
            : this(source.ToObservableCollection())
        {
        }

        public event FilterEventHandler<T> FilterHandler
        {
            add
            {
                lock (this.filterHandlerEventLock)
                {
                    this.filterHandler += value;
                }

                this.Refresh();
            }
            remove
            {
                lock (this.filterHandlerEventLock)
                {
                    this.filterHandler -= value;
                }

                this.Refresh();
            }
        }

        public Func<T, object?>? GroupKey
        {
            get => this.groupKey;
            set
            {
                if (this.SetProperty(ref this.groupKey, value))
                {
                    this.groupsStale = true;
                    this.OnPropertyChanged(nameof(this.Groups));
                }
            }
        }

        public IGroupKeyAlgorithm? GroupKeyAlgorithm
        {
            get => this.groupKeyAlgorithm;
            set
            {
                if (this.SetProperty(ref this.groupKeyAlgorithm, value))
                {
                    this.groupsStale = true;
                    this.OnPropertyChanged(nameof(this.Groups));
                }
            }
        }

        /// <summary>
        /// Gets the items of <see cref="View"/> grouped by <see cref="GroupKey"/> and <see cref="GroupKeyAlgorithm"/>,
        /// ordered by their first item in <see cref="View"/>. Empty if either of them is <c>null</c>.
        /// <para>
        /// This is always the same collection instance, and a group stays the same instance for as long as it exists.
        /// See <see cref="ObservableView{T}"/> for when and how it is updated.
        /// </para>
        /// </summary>
        public IEnumerable<Grouping<T>> Groups
        {
            get
            {
                this.EnsureView();
                if (this.groupsStale)
                {
                    // Cleared first, so that a CollectionChanged handler reading Groups during the reset doesn't regroup again.
                    this.groupsStale = false;
                    try
                    {
                        this.groupIndex.Reset(this.view, this.GetGroupKeySelector());
                    }
                    catch
                    {
                        this.groupsStale = true;
                        throw;
                    }
                }

                return this.groupIndex.Groups;
            }
        }

        /// <summary>
        /// Specifies the delay interval used to throttle search updates while the user is typing.
        /// Helps reduce the frequency of search operations triggered by input changes.
        /// </summary>
        public TimeSpan SearchInputDelay { get; set; } = TimeSpan.FromMilliseconds(500);

        /// <summary>
        /// Gets or sets the search text.
        /// This property can be used for data binding and has the same effect
        /// as using the <code>Search("searchtext")</code> method to perform a search operation.
        /// <para>
        /// <see cref="View"/> and <see cref="Groups"/> apply a new search text the next time they are read.
        /// <see cref="INotifyPropertyChanged.PropertyChanged"/> for them is raised once <see cref="SearchInputDelay"/> has passed
        /// without another change, on the <see cref="SynchronizationContext"/> the search text was set on
        /// (on a thread-pool thread if there is none), so bindings update there.
        /// </para>
        /// </summary>
        public string? SearchText
        {
            get => this.searchText;
            set
            {
                if (this.SetProperty(ref this.searchText, value))
                {
                    this.Invalidate();
                    this.RaiseSearchResultsChangedDelayed();
                }
            }
        }

        public Func<string?, string?>? SearchTextPreprocessor
        {
            get => this.searchTextPreprocessor;
            set
            {
                if (this.SetProperty(ref this.searchTextPreprocessor, value))
                {
                    this.Invalidate();
                    this.OnPropertyChanged(nameof(this.View));
                    this.OnPropertyChanged(nameof(this.Groups));
                }
            }
        }

        public event EventHandler<NotifyCollectionChangedEventArgs>? SourceCollectionChanged;

        /// <summary>
        /// Raised whenever a property on an item contained in <see cref="Source"/> changes,
        /// provided the item implements <see cref="INotifyPropertyChanged"/>. Subscribing to this
        /// event activates per-item change tracking; while there are no subscribers, ObservableView
        /// does not subscribe to individual items' PropertyChanged event, so there is no behavioral
        /// or performance impact on consumers who don't use this feature.
        /// </summary>
        public event EventHandler<ItemPropertyChangedEventArgs<T>>? ItemPropertyChanged
        {
            add
            {
                lock (this.itemPropertyChangedEventLock)
                {
                    var wasActive = this.itemPropertyChanged != null;
                    this.itemPropertyChanged += value;

                    if (!wasActive)
                    {
                        this.SubscribeAllItems();
                    }
                }
            }
            remove
            {
                lock (this.itemPropertyChangedEventLock)
                {
                    this.itemPropertyChanged -= value;

                    if (this.itemPropertyChanged == null)
                    {
                        this.UnsubscribeAllItems();
                    }
                }
            }
        }

        public ObservableCollection<T> Source
        {
            get => this.sourceCollection;
            set
            {
                // Remove previous collection changed event
                if (this.sourceCollection != null)
                {
                    this.sourceCollection.CollectionChanged -= this.HandleSourceCollectionChanged;
                }

                this.sourceCollection = value;

                // Subscribe to collection changed event
                if (this.sourceCollection != null)
                {
                    this.sourceCollection.CollectionChanged += this.HandleSourceCollectionChanged;
                }

                this.HandleSourceCollectionChanged(this.sourceCollection, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
            }
        }

        private void HandleSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            lock (this.itemPropertyChangedEventLock)
            {
                this.UpdateItemTracking(e);
            }

            this.ApplySourceChange(e);
            this.RaiseViewChanged();

            this.SourceCollectionChanged?.Invoke(sender, e);
        }

        private void UpdateItemTracking(NotifyCollectionChangedEventArgs e)
        {
            if (this.itemPropertyChanged == null)
            {
                // No one is listening to ItemPropertyChanged - tracking is inactive.
                return;
            }

            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (e.NewItems != null)
                    {
                        foreach (T item in e.NewItems)
                        {
                            this.SubscribeItem(item);
                        }
                    }

                    break;

                case NotifyCollectionChangedAction.Remove:
                    if (e.OldItems != null)
                    {
                        foreach (T item in e.OldItems)
                        {
                            this.UnsubscribeItem(item);
                        }
                    }

                    break;

                case NotifyCollectionChangedAction.Replace:
                    if (e.OldItems != null)
                    {
                        foreach (T item in e.OldItems)
                        {
                            this.UnsubscribeItem(item);
                        }
                    }

                    if (e.NewItems != null)
                    {
                        foreach (T item in e.NewItems)
                        {
                            this.SubscribeItem(item);
                        }
                    }

                    break;

                case NotifyCollectionChangedAction.Move:
                    // The set of items is unchanged - nothing to (un)subscribe.
                    break;

                case NotifyCollectionChangedAction.Reset:
                default:
                    // OldItems/NewItems are null on Reset (e.g. ObservableCollection.Clear()),
                    // so we resync against the tracked-items bookkeeping instead of the event args.
                    this.UnsubscribeAllItems();
                    this.SubscribeAllItems();
                    break;
            }
        }

        private void SubscribeAllItems()
        {
            if (this.sourceCollection == null)
            {
                return;
            }

            foreach (var item in this.sourceCollection)
            {
                this.SubscribeItem(item);
            }
        }

        private void UnsubscribeAllItems()
        {
            foreach (var trackedItem in this.trackedItems.Keys)
            {
                trackedItem.PropertyChanged -= this.HandleItemPropertyChanged;
            }

            this.trackedItems.Clear();
        }

        private void SubscribeItem(T item)
        {
            if (item is not INotifyPropertyChanged notifyPropertyChanged)
            {
                return;
            }

            // The same item instance can appear more than once in Source - track a reference
            // count so that removing one occurrence doesn't unsubscribe an instance that is
            // still present elsewhere in the collection.
            if (this.trackedItems.TryGetValue(notifyPropertyChanged, out var referenceCount))
            {
                this.trackedItems[notifyPropertyChanged] = referenceCount + 1;
            }
            else
            {
                this.trackedItems[notifyPropertyChanged] = 1;
                notifyPropertyChanged.PropertyChanged += this.HandleItemPropertyChanged;
            }
        }

        private void UnsubscribeItem(T item)
        {
            if (item is not INotifyPropertyChanged notifyPropertyChanged
                || !this.trackedItems.TryGetValue(notifyPropertyChanged, out var referenceCount))
            {
                return;
            }

            if (referenceCount <= 1)
            {
                this.trackedItems.Remove(notifyPropertyChanged);
                notifyPropertyChanged.PropertyChanged -= this.HandleItemPropertyChanged;
            }
            else
            {
                this.trackedItems[notifyPropertyChanged] = referenceCount - 1;
            }
        }

        private void HandleItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (sender is T item)
            {
                this.itemPropertyChanged?.Invoke(this, new ItemPropertyChangedEventArgs<T>(item, e.PropertyName));
                this.ApplyItemChange(item);
            }

            this.RaiseViewChanged();
        }

        /// <summary>
        /// Gets the items of <see cref="Source"/> after search, filter and ordering have been applied.
        /// <para>
        /// This is always the same collection instance. See <see cref="ObservableView{T}"/> for when and how it is updated.
        /// Do not modify it; modify <see cref="Source"/> instead.
        /// </para>
        /// </summary>
        public ObservableCollection<T> View
        {
            get
            {
                this.EnsureView();
                return this.view;
            }
        }

        /// <summary>
        /// Marks <see cref="View"/> and <see cref="Groups"/> as outdated after a settings change;
        /// they are recalculated the next time they are read. Until then, source changes are not applied one by one.
        /// </summary>
        private void Invalidate()
        {
            this.viewStale = true;
            this.groupsStale = true;
            this.searchPredicate = null;
        }

        private void EnsureView()
        {
            if (!this.viewStale)
            {
                return;
            }

            var items = this.ComputeItems();

            // Cleared first, so that a CollectionChanged handler reading View during the reset doesn't recalculate again.
            this.viewStale = false;
            if (!ItemIdentity<T>.SequenceEqual(this.view, items))
            {
                this.view.ResetTo(items);
            }
        }

        private IReadOnlyList<T> ComputeItems()
        {
            var source = this.sourceCollection;
            if (source == null || source.Count == 0)
            {
                return Array.Empty<T>();
            }

            var items = source.Where(this.Matches);
            if (this.orderSpecifications.Count > 0)
            {
                items = PerformOrdering(items, this.orderSpecifications);
            }

            return items.ToList();
        }

        private Func<T, string?>? GetGroupKeySelector()
        {
            if (this.GroupKey is not { } groupKeySelector || this.GroupKeyAlgorithm is not { } groupKeyAlgorithm)
            {
                return null;
            }

            return item => groupKeyAlgorithm.GetGroupKey(groupKeySelector(item));
        }

        /// <summary>
        /// Tells whether <paramref name="item"/> passes the applied search and the filter.
        /// </summary>
        private bool Matches(T item)
        {
            if (!string.IsNullOrEmpty(this.searchText) && !this.GetSearchPredicate()(item))
            {
                return false;
            }

            if (this.filterHandler is FilterEventHandler<T> filterEventHandler)
            {
                var filterEventArgs = new FilterEventArgs<T>(item);
                filterEventHandler.Invoke(this, filterEventArgs);
                return filterEventArgs.IsAllowed;
            }

            return true;
        }

        /// <summary>
        /// Applies a change of <see cref="Source"/> to the view item by item.
        /// A reset, a move of several items, an ambiguous duplicate or filling an empty view marks the view as outdated instead:
        /// a single Reset shows a newly filled list from the top, where list controls (e.g. Android's RecyclerView)
        /// would keep the first row anchored and leave the list scrolled down.
        /// </summary>
        private void ApplySourceChange(NotifyCollectionChangedEventArgs e)
        {
            if (this.viewStale)
            {
                return;
            }

            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add when this.view.Count == 0:
                    this.Invalidate();
                    break;

                case NotifyCollectionChangedAction.Add when e.NewItems != null && e.NewStartingIndex >= 0:
                    this.AddItems(e.NewItems, e.NewStartingIndex);
                    break;

                case NotifyCollectionChangedAction.Remove when e.OldItems != null && e.OldStartingIndex >= 0:
                    this.RemoveItems(e.OldItems, e.OldStartingIndex);
                    break;

                case NotifyCollectionChangedAction.Replace when e.OldItems != null && e.NewItems != null && e.OldStartingIndex >= 0:
                    if (this.RemoveItems(e.OldItems, e.OldStartingIndex))
                    {
                        this.AddItems(e.NewItems, e.OldStartingIndex);
                    }

                    break;

                case NotifyCollectionChangedAction.Move when e.NewItems is { Count: 1 } && e.NewStartingIndex >= 0:
                    this.RepositionItem((T)e.NewItems[0]!, e.NewStartingIndex);
                    break;

                default:
                    this.Invalidate();
                    break;
            }
        }

        private void AddItems(IList newItems, int sourceStartIndex)
        {
            // Appended items (e.g. the next page) come after every item in the view in source order.
            var isAppended = sourceStartIndex + newItems.Count == this.sourceCollection.Count;
            for (var i = 0; i < newItems.Count; i++)
            {
                var item = (T)newItems[i]!;
                if (this.Matches(item))
                {
                    this.InsertIntoView(this.FindInsertIndex(item, sourceStartIndex + i, excludedViewIndex: -1, isAppended), item);
                }
            }
        }

        /// <summary>
        /// Removes the items that were in <see cref="Source"/> from <paramref name="sourceStartIndex"/> on.
        /// Returns <c>false</c> if it marked the view as outdated instead.
        /// </summary>
        private bool RemoveItems(IList oldItems, int sourceStartIndex)
        {
            foreach (var oldItem in oldItems)
            {
                var viewIndex = this.FindViewIndex((T)oldItem!, sourceStartIndex);
                if (viewIndex == AmbiguousIndex)
                {
                    this.Invalidate();
                    return false;
                }

                if (viewIndex >= 0)
                {
                    this.RemoveFromView(viewIndex);
                }
            }

            return true;
        }

        private void ApplyItemChange(T item)
        {
            if (this.viewStale)
            {
                return;
            }

            lock (this.itemPropertyChangedEventLock)
            {
                if (item is INotifyPropertyChanged trackedItem &&
                    this.trackedItems.TryGetValue(trackedItem, out var occurrences) &&
                    occurrences > 1)
                {
                    // The item is in Source more than once; every occurrence would have to follow.
                    this.Invalidate();
                    return;
                }
            }

            this.RepositionItem(item, sourceIndex: -1);
        }

        /// <summary>
        /// Brings a single item up to date after it changed or moved in <see cref="Source"/> (to <paramref name="sourceIndex"/>,
        /// or -1 if it did not move): adds, removes or moves it in the view and its group as needed, and raises nothing if it stays.
        /// </summary>
        private void RepositionItem(T item, int sourceIndex)
        {
            var viewIndex = ItemIdentity<T>.IndexOf(this.view, item, 0);
            if (viewIndex >= 0 && ItemIdentity<T>.IndexOf(this.view, item, viewIndex + 1) >= 0)
            {
                this.Invalidate();
                return;
            }

            var matches = this.Matches(item);
            if (viewIndex < 0)
            {
                if (matches)
                {
                    this.InsertIntoView(this.FindInsertIndex(item, sourceIndex, excludedViewIndex: -1, isAppended: false), item);
                }

                return;
            }

            if (!matches)
            {
                this.RemoveFromView(viewIndex);
                return;
            }

            // Without ordering, a changed item stays where it is: the view keeps the source order.
            var newViewIndex = this.orderComparer == null && sourceIndex < 0
                ? viewIndex
                : this.FindInsertIndex(item, sourceIndex, excludedViewIndex: viewIndex, isAppended: false);

            if (newViewIndex != viewIndex)
            {
                this.MoveInView(viewIndex, newViewIndex);
            }

            if (!this.groupsStale)
            {
                this.groupIndex.Update(newViewIndex, item);
            }
        }

        // The groups are updated before the view: a View.CollectionChanged handler that reads Groups while they are outdated
        // regroups the updated view, which must not get the change a second time.
        // Outdated groups are regrouped from scratch on their next read, so they don't follow single changes.
        private void InsertIntoView(int viewIndex, T item)
        {
            if (!this.groupsStale)
            {
                this.groupIndex.Insert(viewIndex, item);
            }

            this.view.Insert(viewIndex, item);
        }

        private void RemoveFromView(int viewIndex)
        {
            if (!this.groupsStale)
            {
                this.groupIndex.RemoveAt(viewIndex);
            }

            this.view.RemoveAt(viewIndex);
        }

        private void MoveInView(int oldViewIndex, int newViewIndex)
        {
            if (!this.groupsStale)
            {
                this.groupIndex.Move(oldViewIndex, newViewIndex);
            }

            this.view.Move(oldViewIndex, newViewIndex);
        }

        /// <summary>
        /// Finds the view index of <paramref name="item"/>, which was in <see cref="Source"/> at <paramref name="sourceIndex"/>:
        /// -1 if it is not in the view, <see cref="AmbiguousIndex"/> if it is in the view more than once.
        /// </summary>
        private int FindViewIndex(T item, int sourceIndex)
        {
            if (this.orderComparer == null)
            {
                var viewIndex = this.CountViewItemsBefore(sourceIndex, excludedViewIndex: -1);
                return viewIndex < this.view.Count && ItemIdentity<T>.Same(this.view[viewIndex], item) ? viewIndex : -1;
            }

            // Look among the items with the same sort keys first; an item whose sort keys changed without tracking
            // is no longer where they say, so fall back to looking through the whole view.
            var lower = this.FindBound(item, excludedViewIndex: -1, includeEqual: false);
            var upper = this.FindBound(item, excludedViewIndex: -1, includeEqual: true);
            var index = IndexOf(this.view, item, lower, upper);
            if (index < 0)
            {
                lower = 0;
                upper = this.view.Count;
                index = IndexOf(this.view, item, lower, upper);
            }

            if (index >= 0 && IndexOf(this.view, item, index + 1, upper) >= 0)
            {
                return AmbiguousIndex;
            }

            return index;
        }

        private static int IndexOf(IList<T> list, T item, int startIndex, int endIndex)
        {
            for (var i = startIndex; i < endIndex; i++)
            {
                if (ItemIdentity<T>.Same(list[i], item))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Finds where <paramref name="item"/> (at <paramref name="sourceIndex"/> in <see cref="Source"/>, or -1 to look it up)
        /// belongs in the view. With <paramref name="excludedViewIndex"/> (the item's current index, or -1), the result is
        /// an index in the view without that item, as <see cref="ObservableCollection{T}.Move"/> expects.
        /// <paramref name="isAppended"/> tells that every item in the view comes before the item in source order.
        /// </summary>
        private int FindInsertIndex(T item, int sourceIndex, int excludedViewIndex, bool isAppended)
        {
            if (this.orderComparer == null)
            {
                return isAppended
                    ? this.view.Count
                    : this.CountViewItemsBefore(this.ResolveSourceIndex(item, sourceIndex), excludedViewIndex);
            }

            var upper = this.FindBound(item, excludedViewIndex, includeEqual: true);
            if (isAppended)
            {
                return upper;
            }

            var lower = this.FindBound(item, excludedViewIndex, includeEqual: false);
            if (lower == upper)
            {
                return lower;
            }

            // Items with equal sort keys keep their source order, as LINQ's ordering is stable.
            var equalItemsBefore = this.CountEqualViewItemsBefore(item, this.ResolveSourceIndex(item, sourceIndex));
            return Math.Min(lower + equalItemsBefore, upper);
        }

        /// <summary>
        /// Binary search for the first view item that sorts after <paramref name="item"/>
        /// (or, with <paramref name="includeEqual"/> <c>false</c>, the first that does not sort before it).
        /// </summary>
        private int FindBound(T item, int excludedViewIndex, bool includeEqual)
        {
            var low = 0;
            var high = excludedViewIndex >= 0 ? this.view.Count - 1 : this.view.Count;
            while (low < high)
            {
                var middle = low + ((high - low) / 2);
                var viewItem = this.view[excludedViewIndex >= 0 && middle >= excludedViewIndex ? middle + 1 : middle];
                var comparison = this.orderComparer!.Compare(viewItem, item);
                if (comparison < 0 || (includeEqual && comparison == 0))
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low;
        }

        /// <summary>
        /// Counts the items before <paramref name="sourceIndex"/> in <see cref="Source"/> that sort equal to <paramref name="item"/>
        /// and are in the view.
        /// </summary>
        private int CountEqualViewItemsBefore(T item, int sourceIndex)
        {
            var count = 0;
            for (var i = 0; i < sourceIndex; i++)
            {
                var sourceItem = this.sourceCollection[i];
                if (this.orderComparer!.Compare(sourceItem, item) == 0 && this.Matches(sourceItem))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Without ordering, the view is the source with some items left out, in the same order.
        /// So the view index of a source position is the number of view items among the source items before it.
        /// </summary>
        private int CountViewItemsBefore(int sourceIndex, int excludedViewIndex)
        {
            var viewIndex = 0;
            var count = 0;
            for (var i = 0; i < sourceIndex; i++)
            {
                if (viewIndex == excludedViewIndex)
                {
                    viewIndex++;
                }

                if (viewIndex >= this.view.Count)
                {
                    break;
                }

                if (ItemIdentity<T>.Same(this.sourceCollection[i], this.view[viewIndex]))
                {
                    viewIndex++;
                    count++;
                }
            }

            return count;
        }

        private int ResolveSourceIndex(T item, int sourceIndex)
        {
            return sourceIndex >= 0 ? sourceIndex : ItemIdentity<T>.IndexOf(this.sourceCollection, item, 0);
        }

        private string? PreprocessSearchText(string? text)
        {
            if (this.SearchTextPreprocessor != null)
            {
                try
                {
                    return this.SearchTextPreprocessor(text);
                }
                catch (Exception ex)
                {
                    throw new SearchTextPreprocessorException("Failed to preprocess search string.", ex);
                }
            }

            return text;
        }

        /// <summary>
        /// Adds a new order specification for a certain property of given type T.
        /// </summary>
        /// <param name="keySelector">Lambda expression to select the ordering property.</param>
        /// <param name="orderDirection">Order direction in which the selected property shall be sorted.</param>
        public void AddOrderSpecification(Expression<Func<T, object?>> keySelector, OrderDirection orderDirection = OrderDirection.Ascending)
        {
            this.AddOrderSpecificationInternal(keySelector, orderDirection);
            this.RaiseViewChanged();
        }

        /// <inheritdoc />
        void IObservableView.AddOrderSpecification(string propertyName, OrderDirection orderDirection)
        {
            this.AddOrderSpecification(propertyName, orderDirection);
        }

        /// <inheritdoc />
        void IObservableView.RemoveOrderSpecification(string propertyName)
        {
            this.orderSpecifications.RemoveAll(x => x.PropertyName == propertyName);
            this.OnOrderSpecificationsChanged();
        }

        public void AddOrderSpecification(string propertyName, OrderDirection orderDirection = OrderDirection.Ascending)
        {
            var parameter = Expression.Parameter(typeof(T));
            var memberExpression = Expression.Property(parameter, propertyName);
            var keySelector = Expression.Lambda<Func<T, object?>>(memberExpression, parameter);

            this.AddOrderSpecificationInternal(keySelector, orderDirection);
        }

        private void AddOrderSpecificationInternal(Expression<Func<T, object?>> keySelector, OrderDirection orderDirection)
        {
            if (keySelector == null)
            {
                throw new ArgumentNullException(nameof(keySelector));
            }

            var newOrderSpecification = new OrderSpecification<T>(keySelector, orderDirection);
            var index = this.orderSpecifications.FindIndex(x => x.PropertyName == newOrderSpecification.PropertyName);
            if (index > -1)
            {
                this.orderSpecifications[index] = newOrderSpecification;
            }
            else
            {
                this.orderSpecifications.Add(newOrderSpecification);
            }

            this.OnOrderSpecificationsChanged();
        }

        private void OnOrderSpecificationsChanged()
        {
            this.orderComparer = this.orderSpecifications.Count > 0 ? new OrderComparer<T>(this.orderSpecifications) : null;
            this.Invalidate();
        }

        /// <inheritdoc />
        OrderDirection? IObservableView.GetSortSpecification(string propertyName)
        {
            if(propertyName == null)
            {
                throw new ArgumentNullException(nameof(propertyName));
            }

            var orderSpecification = this.orderSpecifications.SingleOrDefault(s => s.PropertyName == propertyName);
            return orderSpecification?.OrderDirection;
        }

        /// <inheritdoc />
        void IObservableView.ClearOrderSpecifications()
        {
            this.orderSpecifications.Clear();
            this.OnOrderSpecificationsChanged();
        }

        /// <inheritdoc />
        public void ClearOrderSpecifications()
        {
            this.orderSpecifications.Clear();
            this.OnOrderSpecificationsChanged();

            this.RaiseViewChanged();
        }

        /// <summary>
        /// Marks <see cref="View"/> and <see cref="Groups"/> as outdated, e.g. after items changed without
        /// <see cref="ItemPropertyChanged"/> tracking or when the filter depends on outside state, and raises
        /// <see cref="INotifyPropertyChanged.PropertyChanged"/> for <see cref="Source"/>, <see cref="View"/> and <see cref="Groups"/>.
        /// Their next read recalculates them with a single Reset (none if nothing changed). Call it on the UI thread when they are bound.
        /// </summary>
        public void Refresh()
        {
            this.Invalidate();
            this.RaiseViewChanged();
        }

        private void RaiseViewChanged()
        {
            this.OnPropertyChanged(nameof(this.Source));
            this.OnPropertyChanged(nameof(this.View));
            this.OnPropertyChanged(nameof(this.Groups));
        }

        ////private Expression AddExpression(ParameterExpression parameterExpression, string propertyName, string value)
        ////{
        ////    Expression returnExpression = null;
        ////    Expression rightExpression = Expression.Constant(value.ToLower());

        ////    var propertyInfo = typeof(T).GetRuntimeProperty(propertyName);
        ////    if (propertyInfo != null)
        ////    {
        ////    Expression left = Expression.Property(parameterExpression, propertyInfo);
        ////    if (left.Type == typeof(string))
        ////    {
        ////        // If the given property is of type string, we want to compare them in lower letters.
        ////        Expression toLowerExpression = left.ToLower();
        ////        Expression removeDiacriticsExpression = Expression.Call(null, typeof(StringExtensions).GetRuntimeMethod("RemoveDiacritics", new[] { typeof(string) }), toLowerExpression);
        ////        Expression containsExpression = removeDiacriticsExpression.Contains(rightExpression);
        ////        returnExpression = Expression.OrElse(containsExpression, toLowerExpression.Contains(rightExpression)); // There are two comparisons done: One with diacritics and one without.
        ////    }
        ////    else if (left.Type == typeof(int))
        ////    {
        ////        // If the given property is of type integer, we want to convert it to string first.
        ////        Expression leftToLower = Expression.Call(left, typeof(int).GetRuntimeMethod("ToString", new Type[] { })); // TODO: use ToLower extension method
        ////        returnExpression = leftToLower.Contains(rightExpression);
        ////    }
        ////    else if (left.Type.GetTypeInfo().IsEnum)
        ////    {
        ////        // TODO: Handle enum localized strings
        ////    }
        ////    }

        ////    return returnExpression;
        ////}

        ////private Expression CreateToLowerContainsExpression(Expression leftExpression, Expression rightExpression)
        ////{
        ////    Expression leftToLower = Expression.Call(leftExpression, typeof(string).GetRuntimeMethod("ToLower", new Type[] { }));
        ////    return Expression.Call(leftToLower, typeof(string).GetRuntimeMethod("Contains", new[] { typeof(string) }), rightExpression);
        ////}

        public ISearchSpecification<T> SearchSpecification { get; private set; }

        private void OnSearchSpecificationChanged(object sender, EventArgs e)
        {
            this.Refresh();
        }

        private void OnSearchSpecificationsCleared(object sender, EventArgs e)
        {
            this.SearchText = string.Empty;
            this.Refresh();
        }

        private static IEnumerable<PropertyInfo> GetSearchableAttributes()
        {
            return typeof(T).GetRuntimeProperties()
                .Where(propertyInfo => propertyInfo.CustomAttributes.Any(attr => attr.AttributeType == typeof(SearchableAttribute)));
        }

        /// <summary>
        /// Performs a search operation using the given search pattern.
        /// The search operation is performed on the properties <code>View</code> and <code>Group</code>.
        /// </summary>
        public void Search(string pattern)
        {
            this.SearchText = pattern;
        }

        public void ClearSearch()
        {
            this.Search(string.Empty);
        }

        /// <summary>
        /// Defines the characters which are relevant for splitting the SearchText
        /// into search words.
        /// </summary>
        public char[] SearchTextDelimiters
        {
            get => this.searchTextDelimiters;
            set
            {
                this.searchTextDelimiters = value;
                this.Invalidate();
            }
        }

        /// <summary>
        /// Defines the logic to be applied between the split search words.
        /// </summary>
        public SearchLogic SearchTextLogic
        {
            get => this.searchTextLogic;
            set
            {
                this.searchTextLogic = value;
                this.Invalidate();
            }
        }

        private void RaiseSearchResultsChangedDelayed()
        {
            // Raised where the search text was set (the UI thread when set via data binding),
            // so that the bindings re-read - and thereby recalculate - View and Groups there.
            var synchronizationContext = SynchronizationContext.Current;
            _ = this.searchTextThrottle.RunWithDelay(this.SearchInputDelay, () =>
            {
                if (synchronizationContext == null)
                {
                    this.RaiseSearchResultsChanged();
                }
                else
                {
                    synchronizationContext.Post(_ => this.RaiseSearchResultsChanged(), null);
                }

                return Task.CompletedTask;
            });
        }

        private void RaiseSearchResultsChanged()
        {
            this.OnPropertyChanged(nameof(this.View));
            this.OnPropertyChanged(nameof(this.Groups));
        }

        private Func<T, bool> GetSearchPredicate()
        {
            return this.searchPredicate ??= this.BuildSearchPredicate(this.searchText);
        }

        /// <summary>
        /// Compiles the search for <paramref name="text"/> once; it is then used for every item until the settings change.
        /// </summary>
        private Func<T, bool> BuildSearchPredicate(string? text)
        {
            var pattern = this.PreprocessSearchText(text);
            if (string.IsNullOrEmpty(pattern))
            {
                return MatchAll;
            }

            var searchStrings = pattern!.Trim().Split(this.SearchTextDelimiters, StringSplitOptions.RemoveEmptyEntries);
            if (searchStrings.Length == 0)
            {
                return MatchNone;
            }

            if (!this.SearchSpecification.Any())
            {
                throw new InvalidOperationException(
                    "Please add at least one search specification either by calling SearchSpecification.Add " +
                    $"or by defining [Searchable] annotations on properties in type {typeof(T).Name} to mark them as searchable.");
            }

            var parameterExpression = Expression.Parameter(typeof(T), "x");
            var baseExpression = this.BuildBaseExpression(parameterExpression, searchStrings, this.SearchTextLogic);
            if (baseExpression == null)
            {
                return MatchNone;
            }

            return Expression.Lambda<Func<T, bool>>(baseExpression, parameterExpression).Compile();
        }

        /// <summary>
        /// This method builds the expression tree from the defined SearchSpecification and the given searchStrings.
        /// </summary>
        private Expression? BuildBaseExpression(ParameterExpression parameterExpression, string[] searchStrings, SearchLogic searchLogic)
        {
            Expression? baseExpression = null;
            foreach (var searchString in searchStrings)
            {
                this.SearchSpecification.ReplaceSearchTextVariables(searchString);

                var expressionBuilder = new ExpressionBuilder(parameterExpression);
                var lastExpression = expressionBuilder.Build(this.SearchSpecification.BaseOperation);
                if (lastExpression != null)
                {
                    if (baseExpression == null)
                    {
                        baseExpression = lastExpression;
                    }
                    else
                    {
                        if (searchLogic == SearchLogic.Or)
                        {
                            baseExpression = Expression.OrElse(baseExpression, lastExpression);
                        }
                        else if (searchLogic == SearchLogic.And)
                        {
                            baseExpression = Expression.AndAlso(baseExpression, lastExpression);
                        }
                        else
                        {
                            throw new InvalidOperationException($"Provided searchLogic '{searchLogic}' is not valid.");
                        }
                    }
                }
                else
                {
                    return null;
                }
            }

            return baseExpression;
        }

        private static IEnumerable<T> PerformOrdering(IEnumerable<T> source, List<OrderSpecification<T>> orderSpecifications)
        {
            IOrderedEnumerable<T> orderedQuery;

            var firstSpecification = orderSpecifications.First();
            if (firstSpecification.OrderDirection == OrderDirection.Ascending)
            {
                orderedQuery = source.OrderBy(firstSpecification.KeySelector);
            }
            else
            {
                orderedQuery = source.OrderByDescending(firstSpecification.KeySelector);
            }

            foreach (var orderSpecification in orderSpecifications.Skip(1))
            {
                if (orderSpecification.OrderDirection == OrderDirection.Ascending)
                {
                    orderedQuery = orderedQuery.ThenBy(orderSpecification.KeySelector);
                }
                else
                {
                    orderedQuery = orderedQuery.ThenByDescending(orderSpecification.KeySelector);
                }
            }

            return orderedQuery;
        }
    }
}