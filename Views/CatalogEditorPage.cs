using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Extensions;
using InventoryMobile.Models.Response;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed class CatalogEditorPage : ContentPage
{
    private readonly Entry _name;
    private readonly Entry _presentation;
    private readonly Label _categoryName;
    private readonly ImageButton _categoryButton;
    private readonly Button _clearCategory;
    private readonly Label _message = new() { IsVisible = false };
    private readonly Button _save = new() { Text = "Save", MinimumHeightRequest = 48, Margin = new Thickness(0, 8, 0, 0) };
    private Guid? _categoryId;
    private bool _working;

    public CatalogEditorPage(InventoryModule module, ModuleItem? item, ModuleRepository repository, ICategoryRepository categories)
    {
        var product = module == InventoryModule.Products;
        Title = item is null ? (product ? "New product" : "New supplier") : (product ? "Edit product" : "Edit supplier");
        _name = new Entry { Text = item?.Name, MaxLength = 80, ReturnType = ReturnType.Done };
        _presentation = new Entry { Text = item?.Presentation, MaxLength = 80, Placeholder = "e.g. 10 mL" };
        _categoryName = new Label { VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.WordWrap };
        _categoryButton = new ImageButton
        {
            Style = (Style)Application.Current!.Resources["InventoryActionIcon"]
        };
        _clearCategory = CreateCategoryAction();
        _clearCategory.Text = "Clear";
        SemanticProperties.SetDescription(_clearCategory, "Clear product category");
        SetCategory(item?.CategoryId, item?.CategoryName);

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
                    (page, token) => categories.GetPageAsync(page, null, token), "Choose a category"), PopupOptions.Empty);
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

        _save.Clicked += async (_, _) => await SaveAsync(module, item, repository);
        var form = new VerticalStackLayout { Padding = 24, Spacing = 12, MaximumWidthRequest = 520 };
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
            categoryField.Add(new Label { Text = "Category (optional)" });
            categoryField.Add(categoryRow);
            form.Add(categoryField);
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

        var presentation = string.IsNullOrWhiteSpace(_presentation.Text) ? null : _presentation.Text.Trim();
        SetWorking(true);
        SetMessage(string.Empty);
        try
        {
            await repository.SaveAsync(module, item, new(name, presentation, _categoryId), CancellationToken.None);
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
                409 => "A record with this name already exists.",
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
        _save.IsEnabled = _categoryButton.IsEnabled = _clearCategory.IsEnabled = !working;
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
