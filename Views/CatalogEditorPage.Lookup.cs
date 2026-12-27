using Flurl.Http;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed partial class CatalogEditorPage
{
    private readonly CatalogSelection _selection = new();
    private CancellationTokenSource? _lookup;
    private readonly Label _catalogDetails = new() { IsVisible = false };

    private readonly Entry _catalogQuery = new()
    {
        Placeholder = "Product name or barcode", MaxLength = 80, ReturnType = ReturnType.Search,
        IsSpellCheckEnabled = false, IsTextPredictionEnabled = false
    };
    private readonly Label _catalogMessage = new() { IsVisible = false };
    private readonly VerticalStackLayout _catalogResults = new() { Spacing = 6 };
    private readonly Button _removeBarcode = new() { Text = "Remove barcode", IsVisible = false, HorizontalOptions = LayoutOptions.Start };
    private string? _catalogName;
    private string? _catalogPresentation;
    private Guid? _catalogCategoryId;
    private readonly Button _searchCatalog = new() { Text = "Search" };
#if IOS || ANDROID
    private readonly Button _scanCatalog = new() { Text = "Scan barcode", HorizontalOptions = LayoutOptions.Start };
#endif
    private Func<Task>? _initialCatalogSearch;

    private void AddCatalogSearch(VerticalStackLayout form, ModuleRepository repository, ICategoryRepository categories,
        string? initialQuery)
    {
        _catalogQuery.Text = initialQuery;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Auto) } };
        row.ColumnSpacing = 8;
        row.Add(_catalogQuery);
        row.Add(_searchCatalog, 1);
        form.Add(row);
        _catalogQuery.Completed += async (_, _) => await SearchAsync();
        _searchCatalog.Clicked += async (_, _) => await SearchAsync();
#if IOS || ANDROID
        _scanCatalog.Clicked += async (_, _) =>
        {
            if (_working) return;
            SetWorking(true);
            try
            {
                var barcode = await BarcodeScanner.ScanAsync(this);
                if (barcode is null) return;
                _catalogQuery.Text = barcode;
            }
            catch (Exception)
            {
                SetMessage("Unable to scan the barcode. Enter it in the search field.");
                return;
            }
            finally
            {
                SetWorking(false);
            }
            await SearchAsync();
        };
        form.Add(_scanCatalog);
#endif
        form.Add(_catalogMessage);
        form.Add(_catalogResults);
        form.Add(_catalogDetails);
        _removeBarcode.Clicked += (_, _) =>
        {
            if (_working) return;
            _selection.Clear();
            ShowCatalogSelection();
            SetMessage(string.Empty);
        };
        form.Add(_removeBarcode);
        if (!string.IsNullOrWhiteSpace(initialQuery))
        {
            _initialCatalogSearch = SearchAsync;
        }

        Task SearchAsync()
        {
            _catalogQuery.Unfocus();
            return RunCatalogLookupAsync(repository, categories, _catalogQuery.Text);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_initialCatalogSearch is { } search)
        {
            _initialCatalogSearch = null;
            await search();
        }
    }

    private void SetCatalogSearchWorking(bool working)
    {
        _catalogQuery.IsEnabled = _searchCatalog.IsEnabled = _removeBarcode.IsEnabled = !working;
#if IOS || ANDROID
        _scanCatalog.IsEnabled = !working;
#endif
    }

    protected override void OnDisappearing()
    {
        _lookup?.Cancel();
        base.OnDisappearing();
    }

    private async Task RunCatalogLookupAsync(ModuleRepository repository, ICategoryRepository categories,
        string? query)
    {
        if (_working)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            SetCatalogMessage("Enter a product name or barcode.");
            _catalogQuery.Focus();
            return;
        }

        SetWorking(true);
        _catalogResults.Clear();
        ClearCatalogMatch();
        SetCatalogMessage("Searching public catalogs…");
        try
        {
            using var lookup = new CancellationTokenSource();
            _lookup = lookup;
            var scope = await repository.QueueKey();
            _selection.StartSearch(query, scope);
            var matches = await repository.SearchCatalogAsync(query.Trim(), scope, lookup.Token);
            SetCatalogMessage(string.Empty);
            if (matches.Length == 0)
            {
                SetCatalogMessage("No products found in the public catalogs. Try another search or enter the product manually.");
                KeepSearchedBarcode();
                return;
            }

            if (matches.Length == 1)
            {
                await ApplyCatalogMatchAsync(matches[0], scope, repository, categories, lookup.Token);
            }
            else
            {
                ShowCatalogResults(matches, scope, repository, categories);
            }
        }
        catch (OperationCanceledException)
        {
            // Leaving the page cancels the search.
        }
        catch (FlurlHttpException exception)
        {
            exception.Call.Response?.Dispose();
            SetCatalogMessage(exception.StatusCode switch
            {
                429 => "The catalog lookup limit was reached. You can still enter the product manually.",
                _ => "Unable to search the public catalogs. Try again or enter the product manually."
            });
            KeepSearchedBarcode();
        }
        catch (Exception)
        {
            SetCatalogMessage("Unable to search the public catalogs. Try again or enter the product manually.");
            KeepSearchedBarcode();
        }
        finally
        {
            _lookup = null;
            SetWorking(false);
        }
    }

    private void ShowCatalogResults(ProductLookupMatch[] matches, string scope, ModuleRepository repository,
        ICategoryRepository categories)
    {
        foreach (var match in matches)
        {
            var detail = string.Join(" · ", new[] { match.Brand, match.PackageSize ?? "Package size not listed", match.Barcode }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            var option = new Button
            {
                Text = $"{match.Name}\n{detail}",
                LineBreakMode = LineBreakMode.WordWrap,
                Padding = new Thickness(12, 8),
                MinimumHeightRequest = 54
            };
            option.Clicked += async (_, _) =>
            {
                if (_working) return;
                SetWorking(true);
                try
                {
                    using var lookup = new CancellationTokenSource();
                    _lookup = lookup;
                    await ApplyCatalogMatchAsync(match, scope, repository, categories, lookup.Token);
                }
                catch (OperationCanceledException)
                {
                    // Leaving the page cancels the lookup.
                }
                catch (FlurlHttpException exception)
                {
                    exception.Call.Response?.Dispose();
                    SetCatalogMessage("Unable to open this product. Try again.");
                }
                catch (InvalidOperationException)
                {
                    SetCatalogMessage("Unable to open this product. Try again.");
                }
                finally
                {
                    _lookup = null;
                    SetWorking(false);
                }
            };
            _catalogResults.Add(option);
        }
    }

    private async Task ApplyCatalogMatchAsync(ProductLookupMatch match, string scope, ModuleRepository repository,
        ICategoryRepository categories, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (match.ExistingProductId is Guid id)
        {
            var existing = await repository.GetProductAsync(id, scope, token);
            token.ThrowIfCancellationRequested();
            await Navigation.PushAsync(new CatalogEditorPage(InventoryModule.Products, existing, repository, categories));
            return;
        }

        _catalogResults.Clear();
        _selection.Select(match);
        _catalogName = match.Name[..Math.Min(match.Name.Length, _name.MaxLength)];
        _name.Text = _catalogName;
        if (string.IsNullOrWhiteSpace(_presentation.Text))
        {
            _catalogPresentation = match.PackageSize;
            _presentation.Text = _catalogPresentation;
        }
        _catalogCategoryId = match.CategoryId;
        SetCategory(match.CategoryId, match.CategoryName);
        ShowCatalogSelection(string.Join(" · ", new[] { match.Brand, match.PackageSize ?? "Package size not listed",
            match.Barcode, match.Source }.Where(value => !string.IsNullOrWhiteSpace(value))));
        SetMessage(match.CategoryId is null ? "Choose a category before saving." : string.Empty);
    }

    // Clears only what the previous product filled in; anything typed by the user stays.
    private void ClearCatalogMatch()
    {
        _selection.Clear();
        if (_catalogName is not null && _name.Text == _catalogName) _name.Text = string.Empty;
        if (_catalogPresentation is not null && _presentation.Text == _catalogPresentation) _presentation.Text = string.Empty;
        if (_catalogCategoryId is not null && _categoryId == _catalogCategoryId) SetCategory(null, null);
        _catalogName = _catalogPresentation = null;
        _catalogCategoryId = null;
        ShowCatalogSelection();
        SetMessage(string.Empty);
    }

    private void KeepSearchedBarcode()
    {
        _selection.KeepSearchedBarcode();
        if (_selection.Barcode is { } barcode)
        {
            ShowCatalogSelection($"Barcode {barcode} will be saved with this product.");
        }
    }

    private void ShowCatalogSelection(string details = "")
    {
        var selected = _selection.Barcode is not null;
        _catalogDetails.Text = details;
        _catalogDetails.IsVisible = _removeBarcode.IsVisible = selected;
        _categoryCaption.Text = selected ? "Category" : "Category (optional)";
        _save.Text = selected ? "Save product" : "Save";
    }

    private void SetCatalogMessage(string text)
    {
        _catalogMessage.Text = text;
        _catalogMessage.IsVisible = text.Length > 0;
    }
}
