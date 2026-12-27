using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Extensions;
using InventoryMobile.Models.Response;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed partial class CatalogEditorPage : ContentPage
{
    private readonly Entry _name;
    private readonly Entry _presentation;
    private readonly Entry _minimumQuantity;
    private readonly Label _categoryName;
    private readonly Label _categoryCaption = new() { Text = "Category (optional)" };
    private readonly ImageButton _categoryButton;
    private readonly Button _clearCategory;
    private readonly Label _supplierName;
    private readonly ImageButton _supplierButton;
    private readonly Button _clearSupplier;
    private readonly Label _message = new() { IsVisible = false };
    private readonly Button _save = new() { Text = "Save", MinimumHeightRequest = 48, Margin = new Thickness(0, 8, 0, 0) };
    private Guid? _categoryId;
    private Guid? _supplierId;
    private bool _working;

    public CatalogEditorPage(InventoryModule module, ModuleItem? item, ModuleRepository repository,
        ICategoryRepository categories, string? catalogQuery = null)
    {
        var product = module == InventoryModule.Products;
        Title = item is null ? (product ? "New product" : "New supplier") : (product ? "Edit product" : "Edit supplier");
        _name = new Entry { Text = item?.Name, MaxLength = 80, ReturnType = ReturnType.Done };
        _presentation = new Entry { Text = item?.Presentation, MaxLength = 80, Placeholder = "e.g. 10 mL" };
        _minimumQuantity = new Entry
        {
            Text = item?.MinimumQuantity?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            MaxLength = 10, Keyboard = Keyboard.Numeric, Placeholder = "No minimum"
        };
        _categoryName = new Label { VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.WordWrap };
        _categoryButton = new ImageButton
        {
            Style = (Style)Application.Current!.Resources["InventoryActionIcon"]
        };
        _clearCategory = CreateCategoryAction();
        _clearCategory.Text = "Clear";
        SemanticProperties.SetDescription(_clearCategory, "Clear product category");
        SetCategory(item?.CategoryId, item?.CategoryName);
        _supplierName = new Label { VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.WordWrap };
        _supplierButton = new ImageButton { Style = (Style)Application.Current!.Resources["InventoryActionIcon"] };
        _clearSupplier = CreateCategoryAction();
        _clearSupplier.Text = "Clear";
        SemanticProperties.SetDescription(_clearSupplier, "Clear product supplier");
        SetSupplier(item?.SupplierId, item?.SupplierName);

        _categoryButton.Clicked += async (_, _) =>
        {
            if (_working)
            {
                return;
            }

            _name.Unfocus();
            _presentation.Unfocus();
            SetWorking(true);
            try
            {
                var selection = await this.ShowPopupAsync<CategoryItem>(new SelectCategoryPopup(
                    (page, token) => categories.GetPageAsync(page, _selection.Barcode is null ? null : true, token), "Choose a category"), PopupOptions.Empty);
                if (selection.Result is { } category)
                {
                    SetCategory(category.Id, category.Name);
                }
            }
            catch (Exception)
            {
                SetMessage("Unable to select a category.");
            }
            finally
            {
                SetWorking(false);
            }
        };
        _clearCategory.Clicked += (_, _) => SetCategory(null, null);
        _supplierButton.Clicked += async (_, _) =>
        {
            if (_working) return;
            SetWorking(true);
            try
            {
                var selection = await this.ShowPopupAsync<CategoryItem>(new SelectCategoryPopup(async (page, token) =>
                {
                    var suppliers = await repository.ListAsync(InventoryModule.Suppliers, page, true, token);
                    return new CategoryPageResponse(suppliers.Items.Select(supplier =>
                        new CategoryItem(supplier.Id, supplier.Name, supplier.IsActive)).ToArray(),
                        suppliers.Page, suppliers.HasNextPage);
                }, "Choose a supplier", "No active suppliers available."), PopupOptions.Empty);
                if (selection.Result is { } supplier)
                {
                    SetSupplier(supplier.Id, supplier.Name);
                }
            }
            catch (Exception)
            {
                SetMessage("Unable to select a supplier.");
            }
            finally
            {
                SetWorking(false);
            }
        };
        _clearSupplier.Clicked += (_, _) => SetSupplier(null, null);

        _save.Clicked += async (_, _) => await SaveAsync(module, item, repository);
        var form = new VerticalStackLayout { Padding = 24, Spacing = 12, MaximumWidthRequest = 520 };
        if (product && item is null)
        {
            AddCatalogSearch(form, repository, categories, catalogQuery);
        }
        form.Add(new Label { Text = "Name" });
        form.Add(_name);
        if (product)
        {
            form.Add(new Label { Text = "Presentation (optional)" });
            form.Add(_presentation);
            var categoryRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection
                {
                    new(GridLength.Star),
                    new(GridLength.Auto),
                    new(GridLength.Auto)
                },
                ColumnSpacing = 6
            };
            categoryRow.Add(_categoryName);
            categoryRow.Add(_categoryButton, 1);
            categoryRow.Add(_clearCategory, 2);

            var categoryField = new VerticalStackLayout { Spacing = 2 };
            categoryField.Add(_categoryCaption);
            categoryField.Add(categoryRow);
            form.Add(categoryField);
            form.Add(new Label { Text = "Minimum stock (optional)" });
            form.Add(_minimumQuantity);
            var supplierRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection
                {
                    new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)
                },
                ColumnSpacing = 6
            };
            supplierRow.Add(_supplierName);
            supplierRow.Add(_supplierButton, 1);
            supplierRow.Add(_clearSupplier, 2);
            form.Add(new Label { Text = "Supplier (optional)" });
            form.Add(supplierRow);
        }
        form.Add(_message);
        form.Add(_save);
        Content = new ScrollView { Content = form };
    }

    private async Task SaveAsync(InventoryModule module, ModuleItem? item, ModuleRepository repository)
    {
        if (_working)
        {
            return;
        }

        var name = _name.Text?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            SetMessage("Enter a name.");
            return;
        }

        if (_selection.Barcode is not null && !_categoryId.HasValue)
        {
            SetMessage("Choose a category before saving.");
            return;
        }

        var presentation = string.IsNullOrWhiteSpace(_presentation.Text) ? null : _presentation.Text.Trim();
        int? minimumQuantity = null;
        if (module == InventoryModule.Products && !string.IsNullOrWhiteSpace(_minimumQuantity.Text))
        {
            if (!int.TryParse(_minimumQuantity.Text, out var value) || value < 0)
            {
                SetMessage("Enter a nonnegative whole minimum stock.");
                return;
            }
            minimumQuantity = value;
        }
        SetWorking(true);
        SetMessage(string.Empty);
        try
        {
            await repository.SaveAsync(module, item, new(name, presentation, _categoryId, minimumQuantity, _supplierId, _selection.Barcode),
                CancellationToken.None, _selection.Scope);
            if (ReferenceEquals(Shell.Current?.CurrentPage, this)
                && ReferenceEquals(Navigation.NavigationStack.LastOrDefault(), this))
            {
                await Navigation.PopAsync();
            }
        }
        catch (ModuleWriteException exception)
        {
            SetMessage(exception.StatusCode switch
            {
                400 => "Check the details and category.",
                409 => _selection.Barcode is null ? "A record with this name already exists." : "A product with this name or barcode already exists.",
                404 or 412 => "This record changed. Go back to load it again.",
                _ => "Unable to save. Please try again."
            });
        }
        catch (Exception)
        {
            SetMessage("Unable to save. Please try again.");
        }
        finally
        {
            SetWorking(false);
        }
    }

    private void SetWorking(bool working)
    {
        _working = working;
        SetCatalogSearchWorking(working);
        _save.IsEnabled = _categoryButton.IsEnabled = _clearCategory.IsEnabled =
            _supplierButton.IsEnabled = _clearSupplier.IsEnabled = !working;
    }

    private void SetCategory(Guid? id, string? name)
    {
        _categoryId = id;
        _categoryName.Text = name ?? (id.HasValue ? "Selected category" : "No category selected");
        _categoryButton.Source = id.HasValue ? "inventory_edit.png" : "inventory_add.png";
        var action = id.HasValue ? "Change product category" : "Choose a category for this product";
        SemanticProperties.SetDescription(_categoryButton, action);
        ToolTipProperties.SetText(_categoryButton, action);
        _clearCategory.IsVisible = id.HasValue;
    }

    private void SetSupplier(Guid? id, string? name)
    {
        _supplierId = id;
        _supplierName.Text = name ?? (id.HasValue ? "Selected supplier" : "No supplier selected");
        _supplierButton.Source = id.HasValue ? "inventory_edit.png" : "inventory_add.png";
        var action = id.HasValue ? "Change product supplier" : "Choose a supplier for this product";
        SemanticProperties.SetDescription(_supplierButton, action);
        ToolTipProperties.SetText(_supplierButton, action);
        _clearSupplier.IsVisible = id.HasValue;
    }

    private static Button CreateCategoryAction()
    {
        var button = new Button
        {
            BackgroundColor = Colors.Transparent,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 13,
            MinimumHeightRequest = 44,
            MinimumWidthRequest = 44,
            Padding = new Thickness(10, 0)
        };
        var resources = Application.Current!.Resources;
        button.SetAppThemeColor(Button.TextColorProperty, (Color)resources["Primary"], (Color)resources["PrimaryDark"]);
        button.SetAppThemeColor(Button.BorderColorProperty, (Color)resources["Gray200"], (Color)resources["Gray500"]);
        return button;
    }

    private void SetMessage(string message)
    {
        _message.Text = message;
        _message.IsVisible = message.Length > 0;
    }
}
