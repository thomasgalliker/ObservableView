using System.Collections.Specialized;

namespace ObservableView.Tests
{
    public class ObservableViewTests
    {
        private const string FilteredStringItemA = "A";
        private const string FilteredStringItemB = "B";
        private const string FilteredStringItemC = "C";

        #region Filtering

        [Fact]
        public void ShouldRetrieveAnUnfilteredView()
        {
            // Arrange
            var stringList = new List<string> { FilteredStringItemA, FilteredStringItemB, FilteredStringItemC };
            var observableStringView = new ObservableView<string>(stringList);

            // Act
            var unfilteredView = observableStringView.View;

            // Assert
            unfilteredView.Should().NotBeNull();
            unfilteredView.Should().HaveCount(3);
            unfilteredView[0].Should().Be(FilteredStringItemA);
            unfilteredView[1].Should().Be(FilteredStringItemB);
            unfilteredView[2].Should().Be(FilteredStringItemC);

            foreach (var sourceItem in observableStringView.Source)
            {
                var sourceitemIsContained = unfilteredView.Contains(sourceItem);
                sourceitemIsContained.Should().BeTrue();
            }

            foreach (var item in unfilteredView)
            {
                var sourceitemIsContained = observableStringView.Source.Contains(item);
                sourceitemIsContained.Should().BeTrue();
            }
        }

        [Fact]
        public void ShouldTestFilterHandlerWithNoFilterApplied()
        {
            // Arrange
            var stringList = new List<string> { FilteredStringItemA, FilteredStringItemB, FilteredStringItemC };
            var observableStringView = new ObservableView<string>(stringList);
            observableStringView.FilterHandler += (_, _) => { };

            // Act
            ObservableCollection<string> filteredView = observableStringView.View;

            // Assert
            filteredView.Should().NotBeNull();
            filteredView.Should().HaveCount(3);
            filteredView[0].Should().Be(FilteredStringItemA);
            filteredView[1].Should().Be(FilteredStringItemB);
            filteredView[2].Should().Be(FilteredStringItemC);
        }

        [Fact]
        public void ShouldTestFilterHandlerWithDefinedFilterCriteria()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.FilterHandler += (_, e) => e.IsAllowed = e.Item.Brand == CarBrand.BMW;

            // Act
            ObservableCollection<Car> filteredView = observableCarsView.View;

            // Assert
            filteredView.Should().NotBeNull();
            filteredView.Should().HaveCount(2);
            filteredView.Single(x => x.Model == CarPool.carBmwM1.Model).Should().NotBeNull();
            filteredView.Single(x => x.Model == CarPool.carBmwM3.Model).Should().NotBeNull();
        }

        [Fact]
        public void ShouldRaisePropertyChangedEventIfNewItemsAreAdded()
        {
            // Arrange
            var receivedEvents = new List<string?>();
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.FilterHandler += (_, e) => e.IsAllowed = e.Item.Brand == CarBrand.BMW;
            observableCarsView.PropertyChanged += (_, e) => receivedEvents.Add(e.PropertyName);

            // Act
            // Let's add 3 new cars. One of them is a BMW which is 'allowed' by the filter criteria.
            // So, all 3 cards should raise a Source PropertyChanged event - but only the BMW should raise a View PropertyChanged event.
            carsList.Add(CarPool.carAudiA4);
            carsList.Add(CarPool.carBmwX5);
            carsList.Add(CarPool.carVwGolfGti);

            ObservableCollection<Car> filteredView = observableCarsView.View;

            // Assert
            filteredView.Should().NotBeNull();
            filteredView.Should().HaveCount(3);
            filteredView.Single(x => x.Model == CarPool.carBmwM1.Model).Should().NotBeNull();
            filteredView.Single(x => x.Model == CarPool.carBmwM3.Model).Should().NotBeNull();
            filteredView.Single(x => x.Model == CarPool.carBmwX5.Model).Should().NotBeNull();

            receivedEvents.Should().HaveCount(9);
            receivedEvents.Count(x => x == "Source").Should().Be(3);
            receivedEvents.Count(x => x == "View").Should().Be(3);
            receivedEvents.Count(x => x == "Groups").Should().Be(3);
        }

        [Fact]
        public void ShouldRaisePropertyChangedEventIfItemsAreRemoved()
        {
            // Arrange
            var receivedEvents = new List<string?>();
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.FilterHandler += (_, e) => e.IsAllowed = e.Item.Brand == CarBrand.BMW;
            observableCarsView.PropertyChanged += (_, e) => receivedEvents.Add(e.PropertyName);

            // Act
            // Let's remove 3 existing cars. The View should then only contain the remaining BMW (M3).
            carsList.Remove(CarPool.carBmwM1);
            carsList.Remove(CarPool.carVwPolo);
            carsList.Remove(CarPool.carAudiA1);

            ObservableCollection<Car> filteredView = observableCarsView.View;

            // Assert
            filteredView.Should().NotBeNull();
            filteredView.Should().HaveCount(1);
            filteredView.Single(x => x.Model == CarPool.carBmwM3.Model).Should().NotBeNull();

            receivedEvents.Should().HaveCount(9);
            receivedEvents.Count(x => x == "Source").Should().Be(3); // 3 Source changes, because we removed 3 new elements
            receivedEvents.Count(x => x == "View").Should().Be(3);
            receivedEvents.Count(x => x == "Groups").Should().Be(3);
        }

        #endregion

        #region Item Property Tracking

        [Fact]
        public void ItemPropertyChanged_Subscribe_RaisesEventWithChangedItemAndPropertyName()
        {
            // Arrange
            var car = new CarViewModel(CarBrand.BMW, "M3");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { car });

            ItemPropertyChangedEventArgs<CarViewModel>? receivedEventArgs = null;
            observableCarsView.ItemPropertyChanged += (_, e) => receivedEventArgs = e;

            // Act
            car.Model = "M3 Competition";

            // Assert
            receivedEventArgs.Should().NotBeNull();
            receivedEventArgs!.Item.Should().BeSameAs(car);
            receivedEventArgs.PropertyName.Should().Be(nameof(CarViewModel.Model));
        }

        [Fact]
        public void ItemPropertyChanged_Subscribe_RefreshesSourceViewAndGroupsPropertyChanged()
        {
            // Arrange
            var car = new CarViewModel(CarBrand.BMW, "M3");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { car });

            var receivedEvents = new List<string?>();
            observableCarsView.ItemPropertyChanged += (_, _) => { };
            observableCarsView.PropertyChanged += (_, e) => receivedEvents.Add(e.PropertyName);

            // Act
            car.Model = "M3 Competition";

            // Assert
            receivedEvents.Should().Contain("Source");
            receivedEvents.Should().Contain("View");
            receivedEvents.Should().Contain("Groups");
        }

        [Fact]
        public void ItemPropertyChanged_NoSubscriber_DoesNotRefreshOrThrow()
        {
            // Arrange
            var car = new CarViewModel(CarBrand.BMW, "M3");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { car });

            var receivedEvents = new List<string?>();
            observableCarsView.PropertyChanged += (_, e) => receivedEvents.Add(e.PropertyName);

            // Act
            car.Model = "M3 Competition";

            // Assert
            receivedEvents.Should().BeEmpty();
        }

        [Fact]
        public void ItemPropertyChanged_Unsubscribe_StopsReceivingEvents()
        {
            // Arrange
            var car = new CarViewModel(CarBrand.BMW, "M3");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { car });

            var receivedEventsCount = 0;
            void Handler(object? sender, ItemPropertyChangedEventArgs<CarViewModel> e) => receivedEventsCount++;
            observableCarsView.ItemPropertyChanged += Handler;

            // Act
            car.Model = "M3 Competition";
            observableCarsView.ItemPropertyChanged -= Handler;
            car.Model = "M3 CS";

            // Assert
            receivedEventsCount.Should().Be(1);
        }

        [Fact]
        public void ItemPropertyChanged_Unsubscribe_DetachesUnderlyingItemPropertyChangedHandler()
        {
            // Arrange
            var car = new CarViewModel(CarBrand.BMW, "M3");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { car });
            void Handler(object? sender, ItemPropertyChangedEventArgs<CarViewModel> e) { }
            observableCarsView.ItemPropertyChanged += Handler;

            car.HasPropertyChangedSubscribers.Should().BeTrue();

            // Act
            observableCarsView.ItemPropertyChanged -= Handler;

            // Assert
            car.HasPropertyChangedSubscribers.Should().BeFalse();
        }

        [Fact]
        public void ItemPropertyChanged_ItemRemovedFromSource_StopsTrackingRemovedItem()
        {
            // Arrange
            var car1 = new CarViewModel(CarBrand.BMW, "M3");
            var car2 = new CarViewModel(CarBrand.BMW, "M1");
            var sourceList = new ObservableCollection<CarViewModel> { car1, car2 };
            var observableCarsView = new ObservableView<CarViewModel>(sourceList);

            var receivedEventsCount = 0;
            observableCarsView.ItemPropertyChanged += (_, _) => receivedEventsCount++;

            // Act
            sourceList.Remove(car2);
            car2.Model = "M1 no longer tracked";

            // Assert
            receivedEventsCount.Should().Be(0);
        }

        [Fact]
        public void ItemPropertyChanged_SourceReassigned_StopsTrackingOldItems()
        {
            // Arrange
            var car1 = new CarViewModel(CarBrand.BMW, "M3");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { car1 });
            observableCarsView.ItemPropertyChanged += (_, _) => { };

            // Act
            observableCarsView.Source = new ObservableCollection<CarViewModel> { new CarViewModel(CarBrand.Audi, "A4") };

            var receivedEventsCount = 0;
            observableCarsView.ItemPropertyChanged += (_, _) => receivedEventsCount++;
            car1.Model = "M3 Competition"; // old, no-longer-tracked instance

            // Assert
            receivedEventsCount.Should().Be(0);
        }

        [Fact]
        public void ItemPropertyChanged_ItemReplacedInSource_TracksNewItemNotOldItem()
        {
            // Arrange
            var car1 = new CarViewModel(CarBrand.BMW, "M3");
            var car2 = new CarViewModel(CarBrand.Audi, "A4");
            var sourceList = new ObservableCollection<CarViewModel> { car1 };
            var observableCarsView = new ObservableView<CarViewModel>(sourceList);

            var receivedEventsCount = 0;
            observableCarsView.ItemPropertyChanged += (_, _) => receivedEventsCount++;

            // Act
            sourceList[0] = car2;
            car1.Model = "M3 Competition"; // old, replaced instance
            car2.Model = "A4 Avant"; // new, tracked instance

            // Assert
            receivedEventsCount.Should().Be(1);
        }

        [Fact]
        public void ItemPropertyChanged_ItemDoesNotImplementINotifyPropertyChanged_NoExceptionThrown()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();
            var observableCarsView = new ObservableView<Car>(carsList);

            // Act
            Action act = () => observableCarsView.ItemPropertyChanged += (_, _) => { };

            // Assert
            act.Should().NotThrow();
        }

        [Fact]
        public void ItemPropertyChanged_DuplicateItemInstanceRemovedOnce_StillTracksRemainingDuplicate()
        {
            // Arrange
            var car = new CarViewModel(CarBrand.BMW, "M3");
            var sourceList = new ObservableCollection<CarViewModel> { car, car };
            var observableCarsView = new ObservableView<CarViewModel>(sourceList);

            var receivedEventsCount = 0;
            observableCarsView.ItemPropertyChanged += (_, _) => receivedEventsCount++;

            // Act
            sourceList.Remove(car); // removes the first occurrence only; car is still present once
            car.Model = "M3 Competition";

            // Assert
            receivedEventsCount.Should().Be(1);
        }

        [Fact]
        public void ItemPropertyChanged_SourceSetToNullWhileActive_DoesNotThrow()
        {
            // Arrange
            var car = new CarViewModel(CarBrand.BMW, "M3");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { car });
            observableCarsView.ItemPropertyChanged += (_, _) => { };

            // Act
            Action act = () => observableCarsView.Source = null!;

            // Assert
            act.Should().NotThrow();
        }

        #endregion

        #region Searching

        [Fact]
        public void ShouldFindItemsOnSearchUsingSearchableAnnotation()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();
            var observableCarsView = new ObservableView<Car>(carsList);

            // Act
            observableCarsView.Search("Polo");

            // Assert
            var searchView = observableCarsView.View;
            searchView.Should().NotBeNull();
            searchView.Should().HaveCount(1);

            searchView.Single(x => x.Model == CarPool.carVwPolo.Model).Should().NotBeNull();
        }

        [Fact]
        public void ShouldFindItemsOnSearchUsingAddSearchSpecification()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();
            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.SearchSpecification
                .Add(c => c.Model, BinaryOperator.Contains)
                .Or(c => c.Year, BinaryOperator.Contains);

            // Act
            observableCarsView.Search("20");

            // Assert
            var searchView = observableCarsView.View;
            searchView.Should().NotBeNull();
            searchView.Should().HaveCount(6); // This not only includes 'Year' filtered items, but also the [Searchable] annotated ones

            searchView.Should().Contain(CarPool.carAudiA1);
            searchView.Should().Contain(CarPool.carAudiA4);
            searchView.Should().Contain(CarPool.carAudiA3);
            searchView.Should().Contain(CarPool.carBmwM1);
            searchView.Should().Contain(CarPool.carBmwM3);
            searchView.Should().Contain(CarPool.carVwGolf);
        }

        [Fact]
        public void ShouldSplitMultipleWordsWithLogicOrOperator()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();
            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.SearchTextDelimiters = new[] { ' ' };
            observableCarsView.SearchTextLogic = SearchLogic.Or;

            // Act
            observableCarsView.Search("M 3");

            // Assert
            var searchView = observableCarsView.View;
            searchView.Should().NotBeNull();
            searchView.Should().HaveCount(3); // The whitespace delimiter should act as logic OR operator

            searchView.Should().Contain(CarPool.carAudiA3);
            searchView.Should().Contain(CarPool.carBmwM1);
            searchView.Should().Contain(CarPool.carBmwM3);
        }

        [Fact]
        public void ShouldSplitMultipleWordsWithLogicAndOperator()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();
            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.SearchTextDelimiters = new[] { ' ' };
            observableCarsView.SearchTextLogic = SearchLogic.And;

            // Act
            observableCarsView.Search("M 3"); // The whitespace delimiter should act as logic AND operator

            // Assert
            var searchView = observableCarsView.View;
            searchView.Should().NotBeNull();
            searchView.Should().HaveCount(1);

            searchView.Should().Contain(CarPool.carBmwM3);
        }

        [Fact]
        public void ShouldUseCustomSearchTextPreprocessor()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();
            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.SearchTextDelimiters = new[] { ' ' };
            observableCarsView.SearchTextPreprocessor = searchText => { return searchText?.Replace("AND", ""); };

            // Act
            observableCarsView.Search("Birthday AND Golf");

            // Assert
            var searchView = observableCarsView.View;
            searchView.Should().NotBeNull();
            searchView.Should().HaveCount(1);

            searchView.Should().Contain(CarPool.carVwGolf);
        }

        [Fact]
        public void ShouldThrowExceptionWhenThereAreNoSearchSpecificationsDefined()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.SearchSpecification.Clear();

            // Act
            observableCarsView.Search("Polo");
            var action = () => { _ = observableCarsView.View; };

            // Assert
            Assert.Throws<InvalidOperationException>(action);
        }

        [Fact]
        public void ShouldClearSearch()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.Search("Polo");

            // Act
            observableCarsView.ClearSearch();

            // Assert
            var searchView = observableCarsView.View;
            searchView.Should().NotBeNull();
            searchView.Should().HaveCount(carsList.Count);
        }

        [Fact]
        public void ShouldClearSearchSpecifications()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.SearchSpecification.Add(c => c.Year, BinaryOperator.Equal); //TODO: Should work with default operator now.
            observableCarsView.Search("2000");

            // Act
            observableCarsView.SearchSpecification.Clear();

            // Assert
            observableCarsView.SearchText.Should().Be(string.Empty);

            var searchView = observableCarsView.View;
            searchView.Should().NotBeNull();
            searchView.Should().HaveCount(carsList.Count);
        }

        #endregion

        #region Grouping

        [Fact]
        public void ShouldGroup_UsingAlphaGroupKeyAlgorithm_ByDefaultToGenerateGroupKeys()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.GroupKey = car => car.Brand.ToString();

            // Act
            var groups = observableCarsView.Groups.ToList();

            // Assert
            observableCarsView.GroupKeyAlgorithm.Should().NotBeNull();
            observableCarsView.GroupKeyAlgorithm.Should().BeOfType<AlphaGroupKeyAlgorithm>();

            groups.Should().NotBeNull();
            groups.Should().HaveCount(3);

            var groupAudi = groups.Single(g => g.Key == "A");
            groupAudi.Should().NotBeNull("AlphaGroupKeyAlgorithm should generate 'a' with the CarBrand.Audi.ToString()");
            groupAudi.Should().HaveCount(3);

            var groupBMW = groups.SingleOrDefault(g => g.Key == "B");
            groupBMW.Should().NotBeNull("AlphaGroupKeyAlgorithm should generate 'b' with the CarBrand.BMW.ToString()");
            groupBMW.Should().HaveCount(2);

            var groupVW = groups.Single(g => g.Key == "V");
            groupVW.Should().NotBeNull("AlphaGroupKeyAlgorithm should generate 'v' with the CarBrand.VW.ToString()");
            groupVW.Should().HaveCount(2);
        }

        [Fact]
        [UseCulture("en-US")]
        public void ShouldGroupAndSort_UsingAlphaGroupKeyAlgorithm()
        {
            // Arrange
            var carsList = CarPool.GetAllCars();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.GroupKey = t => t.CreatedDate;
            observableCarsView.GroupKeyAlgorithm = new MonthGroupAlgorithm();
            observableCarsView.AddOrderSpecification(t => t.CreatedDate, OrderDirection.Descending);

            // Act
            var groups = observableCarsView.Groups.ToList();

            // Assert
            groups.Should().NotBeNull();
            groups.Should().HaveCount(8);

            var groupDecember2016 = groups.ElementAt(0);
            groupDecember2016.Key?.EndsWith("December 2016").Should().BeTrue("MonthGroupAlgorithm should generate group 'December 2016' at position 0 (first)");
            groupDecember2016.Should().HaveCount(1);

            var groupXy = groups.ElementAt(7);
            groupXy.Key?.EndsWith("January 1990").Should().BeTrue("MonthGroupAlgorithm should generate group 'January 1990' at position 0 (first)");
            groupXy.Should().HaveCount(1);
        }

        #endregion

        #region Sorting

        [Fact]
        public void ShouldOrderSingleOrderSpecificationDescending()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.AddOrderSpecification(x => x.Brand, OrderDirection.Descending);

            // Act
            var orderedView = observableCarsView.View;

            // Assert
            orderedView.Should().NotBeNull();
            orderedView.Should().HaveCount(carsList.Count);

            orderedView[0].Brand.Should().Be(CarPool.carVwPolo.Brand); // Frist item in the View should be a VW
            orderedView[5].Brand.Should().Be(CarPool.carAudiA1.Brand); // Last item in the View should be an Audi
        }

        [Fact]
        public void ShouldOrderMultipleOrderSpecificationsUsingPropertyExpression()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.AddOrderSpecification(x => x.Brand);
            observableCarsView.AddOrderSpecification(x => x.Model, OrderDirection.Descending);

            // Act
            var orderedView = observableCarsView.View;

            // Assert
            orderedView.Should().NotBeNull();
            orderedView.Should().HaveCount(carsList.Count);

            orderedView.Should().ContainInOrder(
                CarPool.carAudiA4,
                // The first one should be the Audi A4
                CarPool.carAudiA3,
                CarPool.carAudiA1,
                CarPool.carBmwM3,
                CarPool.carBmwM1,
                CarPool.carVwPolo,
                CarPool.carVwGolf); // The last one should be the VW Golf
        }

        ////[Fact]
        ////public void ShouldOrderMultipleOrderSpecificationsUsingStringPropertyName()
        ////{
        ////    // Arrange
        ////    var carsList = new ObservableCollection<Car>
        ////    {
        ////        Cars.carAudiA1,
        ////        Cars.carAudiA3,
        ////        Cars.carBmwM1,
        ////        Cars.carBmwM3,
        ////        Cars.carVwPolo,
        ////        Cars.carVwGolf
        ////    };

        ////    var observableCarsView = new ObservableView<Car>(carsList);
        ////    observableCarsView.AddOrderSpecification("Brand"); // BUG: Test fails here! FIX!
        ////    observableCarsView.AddOrderSpecification("Model", OrderDirection.Descending);

        ////    // Act
        ////    var orderedView = observableCarsView.View;

        ////    // Assert
        ////    orderedView.Should().NotBeNull();
        ////    orderedView.Should().HaveCount(carsList.Count);

        ////    orderedView[0].Model.Should().Be(Cars.carAudiA3.Model); // The first one should be the Audi A3
        ////    orderedView[1].Model.Should().Be(Cars.carAudiA1.Model);
        ////    orderedView[2].Model.Should().Be(Cars.carBmwM3.Model);
        ////    orderedView[3].Model.Should().Be(Cars.carBmwM1.Model);
        ////    orderedView[4].Model.Should().Be(Cars.carVwPolo.Model);
        ////    orderedView[5].Model.Should().Be(Cars.carVwGolf.Model); // The last one should be the VW Golf
        ////}

        [Fact]
        public void ShouldRemoveOrderSpecifications()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();

            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.AddOrderSpecification(x => x.Brand, OrderDirection.Descending);

            // Act
            observableCarsView.ClearOrderSpecifications();

            // Assert
            var orderedView = observableCarsView.View;

            orderedView.Should().NotBeNull();
            orderedView.Should().HaveCount(carsList.Count);

            orderedView.SequenceEqual(carsList).Should().BeTrue();
        }

        #endregion

        #region In-place updates

        [Fact]
        public void View_WhenSourceItemAdded_KeepsInstanceAndInsertsAtSortedPosition()
        {
            // Arrange
            var carsList = new ObservableCollection<Car> { CarPool.carAudiA1, CarPool.carVwPolo };
            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Ascending);

            var view = observableCarsView.View;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            view.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            carsList.Add(CarPool.carBmwM1);

            // Assert
            observableCarsView.View.Should().BeSameAs(view);
            view.Should().Equal(CarPool.carAudiA1, CarPool.carBmwM1, CarPool.carVwPolo);
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Add);
        }

        [Fact]
        public void View_WhenFilledWhileEmpty_RaisesSingleReset()
        {
            // Arrange
            var carsList = new ObservableCollection<Car>();
            var observableCarsView = new ObservableView<Car>(carsList);

            var view = observableCarsView.View;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            view.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            carsList.Add(CarPool.carAudiA1);

            // Assert
            observableCarsView.View.Should().BeSameAs(view);
            view.Should().Equal(CarPool.carAudiA1);
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Reset);
        }

        [Fact]
        public void Groups_WhenFilledWhileEmpty_RaisesSingleReset()
        {
            // Arrange
            var carsList = new ObservableCollection<Car>();
            var observableCarsView = new ObservableView<Car>(carsList) { GroupKey = c => c.Brand.ToString() };

            var groups = observableCarsView.Groups;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            ((INotifyCollectionChanged)groups).CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            carsList.Add(CarPool.carAudiA1);
            carsList.Add(CarPool.carBmwM1);

            // Assert
            observableCarsView.Groups.Should().BeSameAs(groups);
            groups.Select(g => g.Key).Should().Equal("A", "B");
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Reset);
        }

        [Fact]
        public void View_WhenOrderSpecificationChanged_RaisesSingleReset()
        {
            // Arrange
            var carsList = new ObservableCollection<Car> { CarPool.carAudiA1, CarPool.carBmwM1, CarPool.carVwPolo };
            var observableCarsView = new ObservableView<Car>(carsList);
            observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Ascending);

            var view = observableCarsView.View;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            view.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Descending);

            // Assert
            observableCarsView.View.Should().BeSameAs(view);
            view.Should().Equal(CarPool.carVwPolo, CarPool.carBmwM1, CarPool.carAudiA1);
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Reset);
        }

        [Fact]
        public void Groups_WhenOrderSpecificationChanged_RaisesSingleReset()
        {
            // Arrange
            var carsList = new ObservableCollection<Car> { CarPool.carAudiA1, CarPool.carVwPolo };
            var observableCarsView = new ObservableView<Car>(carsList) { GroupKey = c => c.Brand.ToString() };
            observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Ascending);

            var groups = observableCarsView.Groups;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            ((INotifyCollectionChanged)groups).CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Descending);

            // Assert
            observableCarsView.Groups.Should().BeSameAs(groups);
            groups.Select(g => g.Key).Should().Equal("V", "A");
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Reset);
        }

        [Fact]
        public void View_WhenSourceItemRemoved_RemovesItemWithoutReset()
        {
            // Arrange
            var carsList = new ObservableCollection<Car> { CarPool.carAudiA1, CarPool.carBmwM1, CarPool.carVwPolo };
            var observableCarsView = new ObservableView<Car>(carsList);

            var view = observableCarsView.View;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            view.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            carsList.Remove(CarPool.carBmwM1);

            // Assert
            observableCarsView.View.Should().Equal(CarPool.carAudiA1, CarPool.carVwPolo);
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Remove);
        }

        [Fact]
        public void View_WhenSourceCleared_IsEmpty()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();
            var observableCarsView = new ObservableView<Car>(carsList);
            var view = observableCarsView.View;

            // Act
            carsList.Clear();

            // Assert
            observableCarsView.View.Should().BeSameAs(view);
            view.Should().BeEmpty();
        }

        [Fact]
        public void View_WhenSourceItemReplacedByEqualInstance_ContainsNewInstance()
        {
            // Arrange
            var oldCar = new CarRecord("M3");
            var newCar = new CarRecord("M3");
            var carsList = new ObservableCollection<CarRecord> { oldCar };
            var observableCarsView = new ObservableView<CarRecord>(carsList);
            _ = observableCarsView.View;

            // Act
            carsList[0] = newCar;

            // Assert
            observableCarsView.View.Should().ContainSingle().Which.Should().BeSameAs(newCar);
        }

        [Fact]
        public void View_WhenSameItemContainedTwice_ContainsItTwice()
        {
            // Arrange
            var carsList = new ObservableCollection<Car> { CarPool.carAudiA1, CarPool.carBmwM1 };
            var observableCarsView = new ObservableView<Car>(carsList);
            _ = observableCarsView.View;

            // Act
            carsList.Add(CarPool.carAudiA1);

            // Assert
            observableCarsView.View.Should().Equal(CarPool.carAudiA1, CarPool.carBmwM1, CarPool.carAudiA1);
        }

        [Fact]
        public void Groups_WhenSourceItemsAdded_KeepsGroupInstancesWithoutReset()
        {
            // Arrange
            var carsList = new ObservableCollection<Car> { CarPool.carAudiA1, CarPool.carVwPolo };
            var observableCarsView = new ObservableView<Car>(carsList) { GroupKey = c => c.Brand.ToString() };

            var groups = observableCarsView.Groups;
            var audiGroup = groups.First();
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            ((INotifyCollectionChanged)groups).CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);
            audiGroup.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            carsList.Add(CarPool.carAudiA4);
            carsList.Add(CarPool.carBmwM1);

            // Assert
            observableCarsView.Groups.Should().BeSameAs(groups);
            groups.Select(g => g.Key).Should().Equal("A", "V", "B");
            groups.First().Should().BeSameAs(audiGroup);
            audiGroup.Should().Equal(CarPool.carAudiA1, CarPool.carAudiA4);
            collectionChangedActions.Should().NotContain(NotifyCollectionChangedAction.Reset);
        }

        [Fact]
        public void Groups_WhenOrderingPutsNewItemFirst_InsertsGroupAtTop()
        {
            // Arrange
            var carsList = new ObservableCollection<Car> { CarPool.carVwPolo };
            var observableCarsView = new ObservableView<Car>(carsList) { GroupKey = c => c.Brand.ToString() };
            observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Ascending);
            var vwGroup = observableCarsView.Groups.Single();

            // Act
            carsList.Add(CarPool.carAudiA1);

            // Assert
            observableCarsView.Groups.Select(g => g.Key).Should().Equal("A", "V");
            observableCarsView.Groups.Last().Should().BeSameAs(vwGroup);
        }

        [Fact]
        public void Groups_WhenItemPropertyChangesGroupKey_MovesItemToOtherGroup()
        {
            // Arrange
            var audi = new CarViewModel(CarBrand.Audi, "A4");
            var bmw = new CarViewModel(CarBrand.BMW, "M3");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { audi, bmw })
            {
                GroupKey = c => c.Brand.ToString()
            };
            observableCarsView.ItemPropertyChanged += (_, _) => { };
            var audiGroup = observableCarsView.Groups.First();

            // Act
            bmw.Brand = CarBrand.Audi;

            // Assert
            observableCarsView.Groups.Should().ContainSingle().Which.Should().BeSameAs(audiGroup);
            audiGroup.Should().Equal(audi, bmw);
        }

        [Fact]
        public void Groups_WhenLastItemOfGroupRemoved_RemovesGroup()
        {
            // Arrange
            var carsList = new ObservableCollection<Car> { CarPool.carAudiA1, CarPool.carVwPolo };
            var observableCarsView = new ObservableView<Car>(carsList) { GroupKey = c => c.Brand.ToString() };
            var audiGroup = observableCarsView.Groups.First();

            // Act
            carsList.Remove(CarPool.carVwPolo);

            // Assert
            observableCarsView.Groups.Should().ContainSingle().Which.Should().BeSameAs(audiGroup);
        }

        [Fact]
        public void Groups_WhenGroupKeyRemoved_IsEmpty()
        {
            // Arrange
            var carsList = CarPool.GetDefaultCarsList();
            var observableCarsView = new ObservableView<Car>(carsList) { GroupKey = c => c.Brand.ToString() };
            var groups = observableCarsView.Groups;

            // Act
            observableCarsView.GroupKey = null;

            // Assert
            observableCarsView.Groups.Should().BeSameAs(groups);
            groups.Should().BeEmpty();
        }

        [Fact]
        public async Task SearchText_WhenSetOnSynchronizationContext_RaisesPropertyChangedOnThatContext()
        {
            // Arrange
            var observableCarsView = new ObservableView<Car>(CarPool.GetDefaultCarsList())
            {
                SearchInputDelay = TimeSpan.FromMilliseconds(10)
            };

            var synchronizationContext = new RecordingSynchronizationContext();
            var viewChangedOnContext = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            observableCarsView.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ObservableView<Car>.View))
                {
                    viewChangedOnContext.TrySetResult(SynchronizationContext.Current == synchronizationContext);
                }
            };

            var previousSynchronizationContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(synchronizationContext);

            // Act
            try
            {
                observableCarsView.SearchText = "Polo";
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previousSynchronizationContext);
            }

            // Assert
            var completedTask = await Task.WhenAny(viewChangedOnContext.Task, Task.Delay(TimeSpan.FromSeconds(5)));
            completedTask.Should().BeSameAs(viewChangedOnContext.Task);
            (await viewChangedOnContext.Task).Should().BeTrue();
            observableCarsView.View.Should().Equal(CarPool.carVwPolo);
        }

        [Fact]
        public void Groups_WhenPageAppended_InsertsItemsWithoutReset()
        {
            // Arrange
            var carsList = new RangeObservableCollection<Car>(new[] { CarPool.carAudiA1, CarPool.carBmwM1 });
            var observableCarsView = new ObservableView<Car>(carsList) { GroupKey = c => c.Brand.ToString() };
            observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Ascending);

            var groups = observableCarsView.Groups;
            var audiGroup = groups.First();
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            ((INotifyCollectionChanged)groups).CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);
            audiGroup.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);
            var page = new[] { CarPool.carAudiA4, CarPool.carVwPolo };

            // Act
            carsList.AddRange(page);

            // Assert
            groups.Select(g => g.Key).Should().Equal("A", "B", "V");
            groups.First().Should().BeSameAs(audiGroup);
            audiGroup.Should().Equal(CarPool.carAudiA1, CarPool.carAudiA4);
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Add);
        }

        [Fact]
        public void View_WhenSourceReplaced_RaisesSingleReset()
        {
            // Arrange
            var observableCarsView = new ObservableView<Car>(CarPool.GetDefaultCarsList());
            var view = observableCarsView.View;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            view.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);
            var newCarsList = CarPool.GetAllCars();

            // Act
            observableCarsView.Source = newCarsList;

            // Assert
            observableCarsView.View.Should().BeSameAs(view);
            view.Should().Equal(newCarsList);
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Reset);
        }

        [Fact]
        public void Groups_WhenGroupKeyChanged_RaisesSingleReset()
        {
            // Arrange
            var observableCarsView = new ObservableView<Car>(CarPool.GetDefaultCarsList()) { GroupKey = c => c.Brand.ToString() };
            var groups = observableCarsView.Groups;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            ((INotifyCollectionChanged)groups).CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            observableCarsView.GroupKey = c => c.Model;

            // Assert
            observableCarsView.Groups.Select(g => g.Key).Should().Equal("A", "M", "P", "G");
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Reset);
        }

        [Fact]
        public void View_WhenRead_RaisesNoCollectionChanged()
        {
            // Arrange
            var observableCarsView = new ObservableView<Car>(CarPool.GetDefaultCarsList()) { GroupKey = c => c.Brand.ToString() };
            var view = observableCarsView.View;
            var groups = observableCarsView.Groups;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            view.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);
            ((INotifyCollectionChanged)groups).CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            _ = observableCarsView.View;
            _ = observableCarsView.Groups;

            // Assert
            collectionChangedActions.Should().BeEmpty();
        }

        [Fact]
        public void View_WhenRefreshedWithoutChanges_RaisesNoCollectionChanged()
        {
            // Arrange
            var observableCarsView = new ObservableView<Car>(CarPool.GetDefaultCarsList()) { GroupKey = c => c.Brand.ToString() };
            var view = observableCarsView.View;
            var groups = observableCarsView.Groups;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            view.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);
            ((INotifyCollectionChanged)groups).CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            observableCarsView.Refresh();

            // Assert
            observableCarsView.View.Should().BeSameAs(view);
            observableCarsView.Groups.Should().BeSameAs(groups);
            collectionChangedActions.Should().BeEmpty();
        }

        [Fact]
        public void View_WhenTrackedItemChangesSortKey_RaisesSingleMove()
        {
            // Arrange
            var audi = new CarViewModel(CarBrand.Audi, "A4");
            var bmw = new CarViewModel(CarBrand.BMW, "M3");
            var vw = new CarViewModel(CarBrand.VW, "Golf");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { audi, bmw, vw });
            observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Ascending);
            observableCarsView.ItemPropertyChanged += (_, _) => { };

            var view = observableCarsView.View;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            view.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            audi.Brand = CarBrand.VW;

            // Assert
            observableCarsView.View.Should().Equal(bmw, audi, vw);
            collectionChangedActions.Should().Equal(NotifyCollectionChangedAction.Move);
        }

        [Fact]
        public void View_WhenTrackedItemChangesUnrelatedProperty_RaisesNothing()
        {
            // Arrange
            var audi = new CarViewModel(CarBrand.Audi, "A4");
            var bmw = new CarViewModel(CarBrand.BMW, "M3");
            var observableCarsView = new ObservableView<CarViewModel>(new ObservableCollection<CarViewModel> { audi, bmw })
            {
                GroupKey = c => c.Brand.ToString()
            };
            observableCarsView.AddOrderSpecification(c => c.Brand, OrderDirection.Ascending);
            observableCarsView.ItemPropertyChanged += (_, _) => { };

            var view = observableCarsView.View;
            var groups = observableCarsView.Groups;
            var collectionChangedActions = new List<NotifyCollectionChangedAction>();
            view.CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);
            ((INotifyCollectionChanged)groups).CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);
            groups.First().CollectionChanged += (_, e) => collectionChangedActions.Add(e.Action);

            // Act
            audi.Model = "A6";

            // Assert
            observableCarsView.View.Should().Equal(audi, bmw);
            collectionChangedActions.Should().BeEmpty();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        [InlineData(7)]
        [InlineData(8)]
        public void ViewAndGroups_WhenChangedRandomly_MatchFullRecalculation(int seed)
        {
            // Arrange
            var randomViewChanges = new RandomViewChanges(seed);
            var mismatches = new List<string>();

            // Act
            for (var step = 0; step < 300 && mismatches.Count == 0; step++)
            {
                randomViewChanges.ApplyRandomChanges();
                if (randomViewChanges.FindMismatch() is { } mismatch)
                {
                    mismatches.Add($"Step {step}: {mismatch}");
                }
            }

            // Assert
            mismatches.Should().BeEmpty();
        }

        private sealed record CarRecord(string Model);

        /// <summary>
        /// Runs posted callbacks on the thread pool with itself installed as current context,
        /// so a test can tell whether a callback was dispatched through it.
        /// </summary>
        private sealed class RecordingSynchronizationContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object? state)
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    SetSynchronizationContext(this);
                    d(state);
                });
            }
        }

        #endregion
    }
}
