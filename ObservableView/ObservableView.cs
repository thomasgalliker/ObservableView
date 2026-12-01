using System.Threading.Tasks;
using ObservableView.Searching.Processors;
using ObservableView.Utils;

namespace ObservableView
{
    /// <summary>
    /// ObservableView is a class which adds sorting, filtering, searching and grouping
    /// on top of collections.
    /// </summary>
    [Preserve(AllMembers = true)]
    public class ObservableView<T> : BindableBase, IObservableView
    {
        private readonly object filterHandlerEventLock = new object();
        private readonly object itemPropertyChangedEventLock = new object();
        private readonly Dictionary<INotifyPropertyChanged, int> trackedItems = new Dictionary<INotifyPropertyChanged, int>();

        private readonly List<OrderSpecification<T>> orderSpecifications = new List<OrderSpecification<T>>();
        private readonly TaskDelayer searchTextThrottle = new TaskDelayer();
        private static readonly IEqualityComparer<T> itemComparer = CollectionSynchronizer.GetItemComparer<T>();
        private readonly ResettableObservableCollection<T> view = new ResettableObservableCollection<T>();
        private readonly ResettableObservableCollection<Grouping<T>> groups = new ResettableObservableCollection<Grouping<T>>();
        private bool viewResetPending;
        private bool groupsResetPending;
        private ObservableCollection<T> sourceCollection = new ObservableCollection<T>();

        private string? searchText;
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
                    this.OnPropertyChanged(nameof(this.Groups));
                }
            }
        }

        /// <summary>
        /// Gets the items of <see cref="View"/> grouped by <see cref="GroupKey"/> and <see cref="GroupKeyAlgorithm"/>.
        /// Empty if either of them is <c>null</c>.
        /// <para>
        /// This is always the same collection instance, and so are its groups for as long as their key exists.
        /// Reading the property brings them up to date in place (with Insert/Move/Remove notifications), so a bound
        /// list control keeps its scroll position. Filling it while it is empty, or after the order specifications
        /// changed, raises a single Reset instead, so the list starts at the top. Read it on the UI thread when it is bound.
        /// </para>
        /// </summary>
        public IEnumerable<Grouping<T>> Groups
        {
            get
            {
                var viewItems = this.View;

                if (this.GroupKey is not { } groupKeySelector || this.GroupKeyAlgorithm is not { } groupKeyAlgorithm)
                {
                    if (this.groups.Count > 0)
                    {
                        this.groups.Clear();
                    }

                    return this.groups;
                }

                var targetGroups = viewItems
                    .GroupBy(item => groupKeyAlgorithm.GetGroupKey(groupKeySelector.Invoke(item)))
                    .ToList();

                this.SyncGroups(targetGroups);

                return this.groups;
            }
        }

        private void SyncGroups(List<IGrouping<string?, T>> targetGroups)
        {
            if (this.groups.Count == 0 || this.groupsResetPending)
            {
                this.groups.ResetTo(targetGroups.Select(g => new Grouping<T>(g.Key, g)).ToList());
                this.groupsResetPending = false;
                return;
            }

            var targetKeys = new HashSet<string?>(targetGroups.Select(g => g.Key));
            for (var i = this.groups.Count - 1; i >= 0; i--)
            {
                if (!targetKeys.Contains(this.groups[i].Key))
                {
                    this.groups.RemoveAt(i);
                }
            }

            for (var i = 0; i < targetGroups.Count; i++)
            {
                var targetGroup = targetGroups[i];
                var existingIndex = this.IndexOfGroup(targetGroup.Key, i);
                if (existingIndex < 0)
                {
                    this.groups.Insert(i, new Grouping<T>(targetGroup.Key, targetGroup));
                    continue;
                }

                if (existingIndex != i)
                {
                    this.groups.Move(existingIndex, i);
                }

                CollectionSynchronizer.Sync(this.groups[i], targetGroup.ToList(), itemComparer);
            }
        }

        private int IndexOfGroup(string? key, int startIndex)
        {
            for (var i = startIndex; i < this.groups.Count; i++)
            {
                if (string.Equals(this.groups[i].Key, key, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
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
        /// </summary>
        public string? SearchText
        {
            get => this.searchText;
            set
            {
                if (this.SetProperty(ref this.searchText, value))
                {
                    // The Func<Task> overload continues on the caller's synchronization context (the UI thread when
                    // set via data binding), so bindings re-read View and Groups - and thereby update them - there.
                    _ = this.searchTextThrottle.RunWithDelay(this.SearchInputDelay, () =>
                    {
                        this.OnPropertyChanged(nameof(this.View));
                        this.OnPropertyChanged(nameof(this.Groups));
                        return Task.CompletedTask;
                    });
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

            this.Refresh();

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
            }

            this.Refresh();
        }

        /// <summary>
        /// Gets the items of <see cref="Source"/> after search, filter and ordering have been applied.
        /// <para>
        /// This is always the same collection instance. Reading the property brings it up to date in place
        /// (with Insert/Move/Remove notifications), so a bound list control keeps its scroll position.
        /// Filling it while it is empty, or after the order specifications changed, raises a single Reset instead,
        /// so the list starts at the top.
        /// Read it on the UI thread when it is bound. Do not modify it; modify <see cref="Source"/> instead.
        /// </para>
        /// </summary>
        public ObservableCollection<T> View
        {
            get
            {
                var items = this.ComputeView();
                if (this.view.Count == 0 || this.viewResetPending)
                {
                    this.view.ResetTo(items);
                    this.viewResetPending = false;
                }
                else
                {
                    CollectionSynchronizer.Sync(this.view, items, itemComparer);
                }

                return this.view;
            }
        }

        private List<T> ComputeView()
        {
            // The order of processing is set up in a way to guarantee maximum performance.

            IEnumerable<T> viewCollection = this.Source;
            if (viewCollection != null && viewCollection.Any())
            {
                if (!string.IsNullOrEmpty(this.SearchText))
                {
                    var processedSearchText = this.PreprocessSearchText(this.SearchText);
                    viewCollection = this.PerformSearch(viewCollection, processedSearchText);
                }

                if (this.filterHandler != null)
                {
                    viewCollection = this.GetFilteredCollection(viewCollection);
                }

                if (this.orderSpecifications != null && this.orderSpecifications.Any())
                {
                    viewCollection = PerformOrdering(viewCollection, this.orderSpecifications);
                }
            }
            else
            {
                viewCollection = Array.Empty<T>();
            }

            return viewCollection.ToList();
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
            this.Refresh();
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

        /// <summary>
        /// A new sort order rearranges the whole list. View and Groups are then reset once instead of moving
        /// every item, so a bound list control shows the newly sorted list from the top.
        /// </summary>
        private void OnOrderSpecificationsChanged()
        {
            this.viewResetPending = true;
            this.groupsResetPending = true;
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

            this.Refresh();
        }

        /// <summary>
        /// Raises <see cref="INotifyPropertyChanged.PropertyChanged"/> for <see cref="Source"/>, <see cref="View"/>
        /// and <see cref="Groups"/>. Bindings then re-read <see cref="View"/> and <see cref="Groups"/>, which updates
        /// them in place. Call it on the UI thread when they are bound.
        /// </summary>
        public void Refresh()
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

        private IEnumerable<T> GetFilteredCollection(IEnumerable<T> source)
        {
            if (this.filterHandler is FilterEventHandler<T> filterEventHandler)
            {
                foreach (var item in source)
                {
                    var filterEventArgs = new FilterEventArgs<T>(item);
                    filterEventHandler.Invoke(this, filterEventArgs);

                    if (filterEventArgs.IsAllowed)
                    {
                        yield return item;
                    }
                }
            }
        }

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
        public char[] SearchTextDelimiters { get; set; }

        /// <summary>
        /// Defines the logic to be applied between the split search words.
        /// </summary>
        public SearchLogic SearchTextLogic { get; set; }

        private ObservableCollection<T> PerformSearch(IEnumerable<T> viewCollection, string? pattern)
        {
            var results = new ObservableCollection<T>();

            if (string.IsNullOrEmpty(pattern))
            {
                return viewCollection.ToObservableCollection();
            }

            var searchStrings = pattern!.Trim().Split(this.SearchTextDelimiters, StringSplitOptions.RemoveEmptyEntries);
            if (!searchStrings.Any())
            {
                return results;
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
                return results;
            }

            var queryableDtos = viewCollection.AsQueryable();
            return queryableDtos.Where(baseExpression, parameterExpression).ToObservableCollection();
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