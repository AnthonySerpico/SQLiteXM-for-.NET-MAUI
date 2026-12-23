# INotifyPropertyChanged Support in SQLiteXM

SQLiteXM provides built-in `INotifyPropertyChanged` support through the SxmEntity base class. SxmEntity provides the `SetProperty` 
and `OnPropertyChanged` helpers needed to implement property-change notifications without writing the notification boilerplate 
yourself.

When an entity property uses `SetProperty`, changes to that property are automatically reported through `INotifyPropertyChanged`, 
allowing .NET MAUI controls and other MVVM infrastructure to react to changes.

## Overview

All entities that inherit from SxmEntity implement `INotifyPropertyChanged`, allowing you to:
- Bind entity properties directly to MAUI UI controls
- Get automatic UI updates when entity properties change
- Eliminate repetitive property notification code
- Hold the entities in your ViewModel as properties, and bind your controls to the entity's properties, such as `{Binding Customer.Name}`. You don't need to write a matching property in the ViewModel for each property of the entity

### Quick Start

SxmEntity implements `INotifyPropertyChanged` and provides `SetProperty` and `OnPropertyChanged` helpers. To receive 
property-change notifications, entity properties must use `SetProperty` in their setters or explicitly call `OnPropertyChanged`.

### Basic Entity with Data Binding

```csharp
using SQLiteXM;

[Table(IsColumnAttributeRequired = false)]
public class Customer : SxmEntity
{
	private string? _name;
	public string? Name
	{
		get => _name;
		set => SetProperty(ref _name, value);
	}

	private string? _email;
	public string? Email
	{
		get => _email;
		set => SetProperty(ref _email, value);
	}

	private int _age;
	public int Age
	{
		get => _age;
		set => SetProperty(ref _age, value);
	}
}
```

### XAML Binding

```xml
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			 x:Class="MyApp.CustomerPage">
	<StackLayout Padding="20">
		<Entry Text="{Binding Customer.Name}" 
			   Placeholder="Customer Name" />

		<Entry Text="{Binding Customer.Email}" 
			   Placeholder="Email Address" />

		<Stepper Value="{Binding Customer.Age}" 
				 Minimum="0" 
				 Maximum="120" />

		<Label Text="{Binding Customer.Age, StringFormat='Age: {0}'}" />

		<Button Text="Save" 
				Clicked="OnSaveClicked" />
	</StackLayout>
</ContentPage>
```

### Code-Behind

```csharp
public partial class CustomerPage : ContentPage
{
	public Customer Customer { get; set; }

	public CustomerPage()
	{
		InitializeComponent();

		Customer = new Customer 
		{ 
			Name = "John Doe",
			Email = "john@example.com",
			Age = 30
		};

		BindingContext = this;
	}

	private async void OnSaveClicked(object sender, EventArgs e)
	{
		await Customer.SaveAsync();
		await DisplayAlert("Success", "Customer saved!", "OK");
	}
}
```

When the user types in the `Entry` controls or adjusts the `Stepper`, the `Customer` entity properties update automatically. When you change properties in code, the UI updates automatically.

## API Reference

### SetProperty Method

The `SetProperty` helper method is the recommended way to implement property setters for bindable properties.

#### Basic Overload

```csharp
protected bool SetProperty<T>(
	ref T storage, 
	T value, 
	[CallerMemberName] string? propertyName = null)
```

**Parameters:**
- `storage` - Reference to the backing field
- `value` - New value to assign
- `propertyName` - Property name (automatically provided by compiler)

**Returns:** `true` if the value changed, `false` if it was already equal

**Example:**
```csharp
private string? _firstName;
public string? FirstName
{
	get => _firstName;
	set => SetProperty(ref _firstName, value);
}
```

#### Callback Overload

```csharp
protected bool SetProperty<T>(
	ref T storage, 
	T value, 
	Action onChanged,
	[CallerMemberName] string? propertyName = null)
```

Use this overload when you need to trigger additional logic after a property changes.

**Example with Dependent Properties:**
```csharp
[Table(IsColumnAttributeRequired = false)]
public class Person : SxmEntity
{
	private string? _firstName;
	public string? FirstName
	{
		get => _firstName;
		set => SetProperty(ref _firstName, value, () => 
			OnPropertyChanged(nameof(FullName)));
	}

	private string? _lastName;
	public string? LastName
	{
		get => _lastName;
		set => SetProperty(ref _lastName, value, () => 
			OnPropertyChanged(nameof(FullName)));
	}

	// Computed property - notified when FirstName or LastName changes
	[NotColumn]
	public string FullName => $"{FirstName} {LastName}".Trim();
}
```

### OnPropertyChanged Method

Manually raise the `PropertyChanged` event. Useful for computed properties or custom notification scenarios.

```csharp
protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
```

**Example:**
```csharp
public string DisplayName => $"{FirstName} {LastName}";

private void UpdateName(string first, string last)
{
	_firstName = first;
	_lastName = last;
	OnPropertyChanged(nameof(FirstName));
	OnPropertyChanged(nameof(LastName));
	OnPropertyChanged(nameof(DisplayName));
}
```

## Advanced Scenarios

### Mixed Property Types

Not all properties need to use `SetProperty`. Simple properties that don't require UI binding can remain as auto-properties:

```csharp
[Table(IsColumnAttributeRequired = false)]
public class Order : SxmEntity
{
	// Bindable property for UI
	private decimal _total;
	public decimal Total
	{
		get => _total;
		set => SetProperty(ref _total, value);
	}

	// Simple property - no UI binding needed
	[ForeignKey(foreignTable: "Customer")]
	public long CustomerId { get; set; }

	// Timestamp - no UI binding
	public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
}
```

### Validation and Side Effects

```csharp
[Table(IsColumnAttributeRequired = false)]
public class Product : SxmEntity
{
	private decimal _price;
	public decimal Price
	{
		get => _price;
		set
		{
			value = Math.Max(0, value);

			SetProperty(ref _price, value, () =>
			{
				OnPropertyChanged(nameof(PriceWithTax));
				OnPropertyChanged(nameof(DisplayPrice));
			});
		}
	}

	public decimal TaxRate { get; set; } = 0.08m;

	public decimal PriceWithTax => Price * (1 + TaxRate);

	public string DisplayPrice => $"${Price:F2}";
}
```

### Collection Notifications

For observable collections, use `ObservableCollection<T>`:

```csharp
using System.Collections.ObjectModel;
using System.Linq;

[Table(IsColumnAttributeRequired = false)]
public class ShoppingCart : SxmEntity
{
	private ObservableCollection<CartItem> _items = new();

	public ShoppingCart()
	{
		_items.CollectionChanged += (s, e) => RecalculateTotal();
	}

	[NotColumn]  // Don't persist the collection directly
	public ObservableCollection<CartItem> Items
	{
		get => _items;
	}

	private decimal _total;
	public decimal Total
	{
		get => _total;
		set => SetProperty(ref _total, value);
	}

	public void RecalculateTotal()
	{
		Total = Items.Sum(item => item.Price * item.Quantity);
	}
}
```

Callers add items through the `Items` property. The `CollectionChanged` handler recalculates `Total` automatically:

```csharp
var cart = new ShoppingCart();
cart.Items.Add(new CartItem { Price = 9.99m, Quantity = 2 });
// cart.Total is now 19.98
```

`Items` is read-only, so callers add and remove items on the existing collection and the handler stays attached.

## Using with MVVM Frameworks

### CommunityToolkit.Mvvm

SQLiteXM entities can be used directly with CommunityToolkit.Mvvm. Use entities directly in your ViewModels:

```csharp
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

public partial class CustomerViewModel : ObservableObject
{
	// Entity property - manually implemented
	// Customer already handles its own property notifications
	private Customer? _customer;
	public Customer? Customer
	{
		get => _customer;
		set => SetProperty(ref _customer, value);
	}

	// ViewModel-only properties - use [ObservableProperty]
	[ObservableProperty]
	private bool _isSaving;

	[ObservableProperty]
	private string? _statusMessage;

	[RelayCommand]
	private async Task LoadCustomerAsync(long id)
	{
		IsSaving = true;
		try
		{
			await using (SxmTransaction ctx = new SxmTransaction())
			{
				Customer = await ctx.GetTable<Customer>()
				    .FirstOrDefaultAsync(c => c.id == id);
			}

			StatusMessage = "Customer loaded";
		}
		finally
		{
			IsSaving = false;
		}
	}

	[RelayCommand]
	private async Task SaveAsync()
	{
		if (Customer == null) return;

		IsSaving = true;
		try
		{
			await Customer.SaveAsync();
			StatusMessage = "Saved successfully";
		}
		catch (Exception ex)
		{
			StatusMessage = $"Error: {ex.Message}";
		}
		finally
		{
			IsSaving = false;
		}
	}
}
```

**Important:** Do not use CommunityToolkit.Mvvm's `[ObservableObject]` attribute on SxmEntity-derived classes. 
SxmEntity already implements `INotifyPropertyChanged` and provides the required notification helpers, another 
source of that implementation is unnecessary and can cause conflicts.

```csharp
// ❌ DON'T DO THIS - Causes compiler error
[ObservableObject]
public partial class Customer : SxmEntity { }

// ✅ DO THIS - Use SxmEntity's built-in support
public class Customer : SxmEntity { }
```

### Prism, ReactiveUI, and Other Frameworks

Prism and ReactiveUI ViewModels bind to any `INotifyPropertyChanged` object. The ViewModel below holds a SQLiteXM `Customer` entity. Reassigning `Customer` notifies the view through the ViewModel, and changes to the entity's own properties notify the view through `SxmEntity`:

```csharp
// Prism
public class CustomerViewModel : BindableBase
{
	private Customer? _customer;
	public Customer? Customer
	{
		get => _customer;
		set => SetProperty(ref _customer, value);
	}
}

// ReactiveUI
public class CustomerViewModel : ReactiveObject
{
	private Customer? _customer;
	public Customer? Customer
	{
		get => _customer;
		set => this.RaiseAndSetIfChanged(ref _customer, value);
	}
}
```

## Performance Considerations

### Change Detection

`SetProperty` uses `EqualityComparer<T>.Default.Equals()` to check if the value actually changed:

```csharp
// No event fired if value is the same
customer.Name = "John";
customer.Name = "John";  // No PropertyChanged event - value unchanged
```

This prevents unnecessary UI updates when the same value is assigned multiple times.

### Minimal Overhead

The `INotifyPropertyChanged` implementation adds minimal overhead:
- Efficient change detection: `SetProperty` performs an equality comparison and raises an event only when the value changes
- INotifyPropertyChanged is used for in-memory property-change notification and does not impact database operations or query performance

### When to Skip SetProperty

For write-only or internal properties that never bind to UI, you can skip `SetProperty`:

```csharp
[Table(IsColumnAttributeRequired = false)]
public class AuditLog : SxmEntity
{
	// These don't need UI binding
	public string? Action { get; set; }
	public DateTime Timestamp { get; set; }
	public string? UserId { get; set; }
}
```

## Common Patterns

### Master-Detail Binding

```csharp
public partial class OrderViewModel : ObservableObject
{
	private Order? _selectedOrder;
	public Order? SelectedOrder
	{
		get => _selectedOrder;
		set
		{
			if (SetProperty(ref _selectedOrder, value))
			{
				// Load order details when selection changes
				_ = LoadOrderDetailsAsync();
			}
		}
	}

	[ObservableProperty]
	private ObservableCollection<OrderItem> _orderItems = new();

	private async Task LoadOrderDetailsAsync()
	{
		Order? order = SelectedOrder;
		if (order == null) return;

		await using SxmTransaction ctx = new SxmTransaction();
		List<OrderItem> items = await ctx.GetTable<OrderItem>()
			.Where(i => i.OrderId == order.id)
			.ToListAsync();

		// Ignore results if the selection changed while the query was running
		if (order != SelectedOrder) return;

		OrderItems = new ObservableCollection<OrderItem>(items);
	}
}
```

### Search and Filter

```csharp
public partial class CustomerListViewModel : ObservableObject
{
	[ObservableProperty]
	private string? _searchText;

	[ObservableProperty]
	private ObservableCollection<Customer> _customers = new();

	private int _searchVersion;

	partial void OnSearchTextChanged(string? value)
	{
		_ = SearchCustomersAsync();
	}

	private async Task SearchCustomersAsync()
	{
		int version = ++_searchVersion;

		await using SxmTransaction ctx = new SxmTransaction();

		IQueryable<Customer> query = ctx.GetTable<Customer>().AsQueryable();

		if (!string.IsNullOrWhiteSpace(SearchText))
		{
			query = query.Where(c => 
				c.Name!.Contains(SearchText) || 
				c.Email!.Contains(SearchText));
		}

		List<Customer> results = await query.ToListAsync();

		if (version != _searchVersion) return;

		Customers = new ObservableCollection<Customer>(results);
	}
}
```

### Real-Time Updates

```csharp
[Table(IsColumnAttributeRequired = false)]
public class SensorReading : SxmEntity
{
	private double _temperature;
	public double Temperature
	{
		get => _temperature;
		set => SetProperty(ref _temperature, value, UpdateAlerts);
	}

	private bool _isAlertActive;
	public bool IsAlertActive
	{
		get => _isAlertActive;
		set => SetProperty(ref _isAlertActive, value);
	}

	private void UpdateAlerts()
	{
		IsAlertActive = Temperature > 100 || Temperature < 0;
	}
}
```
```xml
<!-- In your XAML -->
<Label Text="{Binding Temperature, StringFormat='Temp: {0:F1}°C'}" />
<Label Text="ALERT!" 
	   IsVisible="{Binding IsAlertActive}"
	   TextColor="Red" />
```

### Updating from Background Threads

`await` continuations in MVVM code usually return to the UI thread. If you update an entity from a background thread, such as a timer, sensor callback, or `Task.Run`, marshal the change to the UI thread. Property-change notifications update bound controls, and MAUI controls must be updated on the UI thread:

```csharp
MainThread.BeginInvokeOnMainThread(() =>
{
	Temperature = reading;
});
```

## Troubleshooting

### UI Not Updating

**Problem:** Changes to entity properties don't update the UI.

**Solution:** Ensure you're using `SetProperty` in the property setter:

```csharp
// ❌ Wrong - no notification
public string? Name { get; set; }

// ✅ Correct - uses SetProperty
private string? _name;
public string? Name
{
	get => _name;
	set => SetProperty(ref _name, value);
}
```

### Binding Context Issues

**Problem:** Binding doesn't work at all.

**Solution:** Set the `BindingContext` to a single ViewModel that holds the entity, and declare the matching `x:DataType` in XAML:

```xml
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			 xmlns:local="clr-namespace:MyApp"
			 x:Class="MyApp.CustomerPage"
			 x:DataType="local:CustomerViewModel">
	<Entry Text="{Binding Customer.Name}" />
</ContentPage>
```

```csharp
// CustomerPage.xaml.cs
public partial class CustomerPage : ContentPage
{
	public CustomerPage()
	{
		InitializeComponent();
		BindingContext = new CustomerViewModel();
	}
}
```

`x:DataType` enables compile-time binding checks and must match the type assigned to `BindingContext`. `xmlns:local` maps the ViewModel's namespace; change `MyApp` to your project's namespace.

### Computed Property Not Updating

**Problem:** A computed property doesn't refresh when dependencies change.

**Solution:** Manually call `OnPropertyChanged` for the computed property:

```csharp
private string? _firstName;
public string? FirstName
{
	get => _firstName;
	set => SetProperty(ref _firstName, value, () => 
		OnPropertyChanged(nameof(FullName)));  // Notify dependent property
}

public string FullName => $"{FirstName} {LastName}";
```

## Best Practices

1. **Use `SetProperty` for UI-bound properties** - Any property that binds to XAML should use `SetProperty`
2. **Keep auto-properties for simple data** - Foreign keys, timestamps, and internal state can remain auto-properties
3. **Minimize notifications in loops** - Batch updates and notify once if possible
4. **Use computed properties wisely** - Remember to notify dependent properties when their inputs change
5. **Leverage the callback overload** - Use `SetProperty` with a callback for validation and side effects

## Migration Guide

### From Manual INotifyPropertyChanged

If you previously implemented `INotifyPropertyChanged` manually:

**Before:**
```csharp
public class Customer : SxmEntity, INotifyPropertyChanged
{
	public event PropertyChangedEventHandler? PropertyChanged;

	private string? _name;
	public string? Name
	{
		get => _name;
		set
		{
			if (_name != value)
			{
				_name = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
			}
		}
	}
}
```

**After:**
```csharp
public class Customer : SxmEntity  // Already implements INotifyPropertyChanged
{
	private string? _name;
	public string? Name
	{
		get => _name;
		set => SetProperty(ref _name, value);  // Much simpler!
	}
}
```

### From ViewModel Wrappers

If you previously wrapped entities in ViewModels just for binding:

**Before:**
```csharp
public class CustomerViewModel : INotifyPropertyChanged
{
	private readonly Customer _customer;

	public string? Name
	{
		get => _customer.Name;
		set
		{
			_customer.Name = value;
			OnPropertyChanged();
		}
	}
	// ... repeat for every property
}
```

**After:**
```csharp
// Just use the entity directly!
public Customer Customer { get; set; }

// Bind in XAML
<Entry Text="{Binding Customer.Name}" />
```
