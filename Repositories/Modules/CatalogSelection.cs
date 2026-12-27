namespace InventoryMobile.Repositories.Modules;

/// <summary>Barcode that will be saved with a new product, and the workspace where it was searched.</summary>
public sealed class CatalogSelection
{
    private string _query = string.Empty;
    private string? _searchScope;

    public string? Barcode { get; private set; }
    public string? Scope { get; private set; }

    /// <summary>Forgets the previous product, so its barcode is never saved with another one.</summary>
    public void StartSearch(string query, string scope)
    {
        Clear();
        _query = query.Trim();
        _searchScope = scope;
    }

    public void Select(ProductLookupMatch match) => Set(match.Barcode);

    /// <summary>Keeps a typed or scanned barcode when the product must be entered manually.</summary>
    public void KeepSearchedBarcode()
    {
        if (IsBarcode(_query))
        {
            Set(_query);
        }
    }

    public void Clear()
    {
        Barcode = Scope = _searchScope = null;
        _query = string.Empty;
    }

    private void Set(string barcode)
    {
        Barcode = barcode;
        Scope = _searchScope;
    }

    // Same GTIN rule as the API, which rejects any other barcode when a product is created.
    private static bool IsBarcode(string value)
    {
        if (value.Length is not (8 or 12 or 13 or 14) || !value.All(char.IsAsciiDigit) || value.All(digit => digit == '0'))
        {
            return false;
        }

        var sum = 0;
        for (var index = 0; index < value.Length; index++)
        {
            sum += (value[index] - '0') * ((value.Length - index) % 2 == 0 ? 3 : 1);
        }

        return sum % 10 == 0;
    }
}
