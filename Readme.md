# ObservableView
[![Version](https://img.shields.io/nuget/v/ObservableView.svg)](https://www.nuget.org/packages/Paging.NET)  [![Downloads](https://img.shields.io/nuget/dt/ObservableView.svg)](https://www.nuget.org/packages/Paging.NET) [![Buy Me a Coffee](https://img.shields.io/badge/support-buy%20me%20a%20coffee-FFDD00)](https://buymeacoffee.com/thomasgalliker)

ObservableView is a lightweight wrapper for .NET collections that adds robust search, filter, sort, and group functionalities. It extends the familiar ObservableCollection by providing additional features that are commonly required but not available out of the box.

The goal of ObservableView is to offer a clean, powerful, and consistent API for working with collections, while preserving broad compatibility across .NET platforms.

### Download and Install ObservableView
This library is available on NuGet: https://www.nuget.org/packages/ObservableView/
Use the following command to install ObservableView using NuGet package manager console:

    PM> Install-Package ObservableView

You can use this library in any .NET project which is compatible to .NET Standard 2.0 and higher.

### API Usage
#### Basic MVVM data binding with List Views
The usage of `ObservableView<T>` is not much different from `ObservableCollection<T>`:
1) Create a public `ObservableView<T>` property in your ViewModel.
```C#
public ObservableView<Mall> MallList { get; }
```

2) Fill the `ObservableView<T>.Source` with item view models.
```C#
public MallListViewModel(IMallService mallService)
{
	var allMalls = mallService.GetAllMalls();
	this.MallList = new ObservableView<Mall>(allMalls);
}
```

3) Create a View with a ListView (or any other collection control) and bind the items source to `ObservableView<T>.View`.
```C#
<ListView ItemsSource="{Binding MallList.View}">
	<ListView.View>
		<GridView>
			<!--Title-->
			<GridViewColumn Header="Title" Width="Auto">
				<GridViewColumn.CellTemplate>
					<DataTemplate>
						<TextBlock Text="{Binding Title}" />
					</DataTemplate>
				</GridViewColumn.CellTemplate>
			</GridViewColumn>

			<!--Subtitle-->
			<GridViewColumn Header="Subtitle" Width="Auto">
				<GridViewColumn.CellTemplate>
					<DataTemplate>
						<TextBlock Text="{Binding Subtitle}" />
					</DataTemplate>
				</GridViewColumn.CellTemplate>
			</GridViewColumn>
		</GridView>
	</ListView.View>
</ListView>
```

As you can observe in the example above, the XAML view binds to `MallList.View`. This is important in order to reflect operation (search, filter, group...) performed on the source collection.

#### Add, remove, update source collection
If you need to add or remove items of the source collection, you can simply do so by manipulating the MallList.Source property. By doing so, it automatically refreshes all dependent properties (e.g. View).

`View` and `Groups` always return the same collection instances. Items added to or removed from `Source` are inserted into, moved within or removed from them one by one, so a bound list (e.g. a MAUI `CollectionView` with infinite scrolling) keeps its scroll position. A new search text, filter, sort order or grouping, or a call to `Refresh()`, recalculates them on their next read with a single reset. A bound list does not necessarily start at the top after a reset (MAUI's `CollectionView` keeps the first visible item in view, see `ItemsUpdatingScrollMode`), so scroll it to the top yourself if that is wanted (e.g. after a new sort order).

Threading works as with `ObservableCollection<T>`: while `View` or `Groups` is bound, change `Source` and the search, filter, sort and grouping settings on the UI thread.

#### Track item property changes
If the items in your source collection implement `INotifyPropertyChanged`, ObservableView can notify you whenever a property of one of those items changes, and it automatically refreshes `View`/`Groups` so that sort/filter/search/group results stay up to date:
```C#
this.MallsList.ItemPropertyChanged += this.MallsList_ItemPropertyChanged;
```
```C#
private void MallsList_ItemPropertyChanged(object sender, ObservableView.Tracking.ItemPropertyChangedEventArgs<Mall> e)
{
	Console.WriteLine($"{e.PropertyName} changed on {e.Item}");
}
```
Subscribing to `ItemPropertyChanged` is opt-in: ObservableView only subscribes to individual items' `PropertyChanged` event while there is at least one subscriber, so there is no performance impact for consumers who do not use this feature. Items that do not implement `INotifyPropertyChanged` are silently ignored.

#### Search
Two steps are necessary in order to enable the search functionality:
1) Define search specification(s) for properties of your collection item type ```T```:
- Call ```SearchSpecification.Add``` for searchable properties:
```C#
this.MallsList.SearchSpecification.Add(x => x.Title, BinaryOperator.Contains);
this.MallsList.SearchSpecification.Add(x => x.Subtitle, BinaryOperator.Contains);
```
- Alternative: Annotate searchable properties with ```[Searchable]``` 
2) The search operation can be triggered either from within the ViewModel using ```ObservableView.Search(...)``` method or by binding ```ObservableView.SearchText``` in XAML to an input textbox.

#### Filtering
1) Subscribe FilterHandler event:
```C#
this.MallsList.FilterHandler += this.MallsList_FilterHandler;
```

2) Specify with each collection item if it is filtered or not:
```C#
private void MallsList_FilterHandler(object sender, ObservableView.Filtering.FilterEventArgs<Mall> e)
{
	if (e.Item.Title.Contains("Aber"))
	{
		e.IsAllowed = false;
	}
}
```

#### Sorting
There are many ways of how collections can be presented with defined sort orders. Method AddOrderSpecification can be used to set-up sort specifications for properties of type T.
```C#
this.MallsList.AddOrderSpecification(x => x.Title, OrderDirection.Ascending);
this.MallsList.AddOrderSpecification(x => x.Subtitle, OrderDirection.Descending);
```

In the XAML, we could either bind the ItemsSource property to MallsList.View or we can use the attached dependency property ```ObservableViewExtensions.ObservableView``` to bind MallsList directly to the DataGrid. The latter approach enables you to make use of multi-column sorting using the DataGrid headers.
```C#
<DataGrid netfx:ObservableViewExtensions.ObservableView="{Binding MallsList}"
		  AutoGenerateColumns="False">
	<DataGrid.Columns>
		<DataGridTextColumn Binding="{Binding Title}" Header="Title" CanUserSort="True" SortMemberPath="Title"/>
		<DataGridTextColumn Binding="{Binding Subtitle}" Header="Subtitle" CanUserSort="True" SortMemberPath="Subtitle"/>
	</DataGrid.Columns>
</DataGrid>
```

TODO: Describe how to use IComparer with custom column sort algorithms.

#### Grouping
ObservableView allows to specify a grouping algorithm as well as the key by which the collection is grouped:
```C#
this.MallsList.GroupKeyAlogrithm = new AlphaGroupKeyAlgorithm();
this.MallsList.GroupKey = mall => mall.Title;
```

### Performance considerations
Performance is a critical success factor for ObservableView. ObservableView has been tested with ten thousands of data records with good results. If you run into performance bottlenecks caused by ObservableView, do not hesitate to open a new issue.

### Contribution
Contributors welcome! If you find a bug or you want to propose a new feature, feel free to do so by opening a new issue on github.com.
