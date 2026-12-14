using System.Globalization;
using Flurl.Http;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed partial class OperationsPage
{
    private void BeginForm(string title)
    {
        _rows.Clear();
        _rows.Add(Heading(title));
        _rows.Add(ActionButton("‹ Back", t => LoadAsync(_page, t)));
        _ = _scroll.ScrollToAsync(0, 0, false);
    }

    private Entry Field(string title, object? value, int length = 160, bool numeric = false)
    {
        _rows.Add(new Label { Text = title });
        var entry = new Entry { Text = value?.ToString() ?? "", MaxLength = length,
            Keyboard = numeric ? Keyboard.Numeric : Keyboard.Default };
        SemanticProperties.SetDescription(entry, title);
        _rows.Add(entry);
        return entry;
    }

    private Entry Number(string title, object value) => Field(title, value, 28, true);

    private static int Whole(Entry entry, int min = 0, int max = int.MaxValue) =>
        int.TryParse(entry.Text, out var n) && n >= min && n <= max
            ? n : throw new FormatException($"Enter a whole number from {min} to {max}.");

    private static decimal Money(Entry entry) =>
        decimal.TryParse(entry.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var n) && n is >= 0 and <= 1000000000
            ? n : throw new FormatException($"Enter a nonnegative amount using {CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator} for decimals.");

    private static string Required(Entry entry) => !string.IsNullOrWhiteSpace(entry.Text)
        ? entry.Text.Trim() : throw new FormatException("Complete the required fields.");

    private void Submit(string text, Func<CancellationToken, Task> write)
    {
        var feedback = new Label();
        _rows.Add(feedback);
        _rows.Add(ActionButton(text, async t =>
        {
            try { await SaveAsync(write, t); }
            catch (FormatException e) { feedback.Text = e.Message; }
        }));
    }

    private async Task SaveAsync(Func<CancellationToken, Task> write, CancellationToken token)
    {
        await write(token);
        token.ThrowIfCancellationRequested();
        _rows.Clear();
        try { await LoadAsync(_page, token); }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            if (e is FlurlHttpException http) http.Call.Response?.Dispose();
            await DisplayAlertAsync("Saved", "Refresh to load the latest data.", "OK");
        }
    }

    private void PolicyForm(ManagedItem item)
    {
        BeginForm(item.Name);
        var supply = new Switch { IsToggled = item.Supply };
        SemanticProperties.SetDescription(supply, "Classify as supply");
        _rows.Add(new Label { Text = "Classify as supply" });
        _rows.Add(supply);
        var sku = Field("SKU", item.Sku, 60);
        var barcode = Field("Barcode", item.Barcode, 80);
        var unit = Field("Unit *", item.Unit, 24);
        var location = Field("Storage location", item.Location, 100);
        var minimum = item.MinimumQuantity ?? 0;
        var maximum = Number($"Maximum (minimum {minimum})", Math.Max(minimum, item.Maximum));
        var safety = Number("Safety stock", item.Safety);
        var lead = Number("Supplier lead time in days", item.LeadDays);
        var minimumOrder = Number("Minimum order", item.MinimumOrder);
        var cost = Number("Unit cost", item.Cost ?? 0m);
        var currency = Field("Currency code *", item.Currency, 3);
        Submit("Save item settings", t =>
        {
            var max = Whole(maximum, minimum);
            return _operations.SavePolicyAsync(item with
            {
                Supply = supply.IsToggled, Sku = sku.Text, Barcode = barcode.Text, Unit = Required(unit),
                Maximum = max, Safety = Whole(safety, max: max), LeadDays = Whole(lead, max: 3650),
                MinimumOrder = Whole(minimumOrder), Cost = Money(cost), Currency = Required(currency).ToUpperInvariant(),
                Location = location.Text
            }, t);
        });
    }

    private void SupplierForm(ModuleItem supplier, SupplierDetails profile)
    {
        BeginForm(supplier.Name);
        var name = Field("Legal name", profile.LegalName);
        var tax = Field("Tax number", profile.TaxNumber);
        var phone = Field("Phone / WhatsApp", profile.Phone);
        var email = Field("Email", profile.Email);
        var address = Field("Address", profile.Address, 300);
        var contact = Field("Contact", profile.Contact);
        var terms = Field("Payment terms", profile.Terms);
        var lead = Number("Lead time in days", profile.LeadDays);
        var rating = Number("Rating (0–5)", profile.Rating);
        var notes = Field("Notes", profile.Notes, 500);
        Submit("Save profile", t => _operations.SaveSupplierAsync(supplier.Id,
            new SupplierDetails(profile.Version, name.Text, tax.Text, phone.Text, email.Text, address.Text,
                contact.Text, terms.Text, Whole(lead, max: 3650), Whole(rating, max: 5), notes.Text), t));
    }

    private void ConsumptionForm(ManagedItem item)
    {
        BeginForm($"Consume · {item.Name}");
        var id = Guid.NewGuid();
        var amount = Number($"Units (up to {item.Quantity})", 1);
        var department = Field("Department *", null, 80);
        var reason = Field("Reason *", null, 160);
        Submit("Record consumption", token => _operations.ConsumeAsync(item, id, Whole(amount, 1, item.Quantity),
            Required(reason), Required(department), token));
    }

    private async Task DraftFormAsync(ManagedItem[] items)
    {
        var token = _active!.Token;
        var first = items[0];
        var product = await _operations.ProductAsync(first.Id, token);
        if (product.SupplierId != first.SupplierId)
        {
            await DisplayAlertAsync("Supplier changed", "Refresh to get the latest supplier.", "OK");
            return;
        }
        var supplier = product.SupplierName;
        token.ThrowIfCancellationRequested();
        BeginForm($"New order · {supplier} · {first.Currency}");
        var id = Guid.NewGuid();
        var lines = new List<Func<OrderLineInput>>();
        foreach (var item in items)
        {
            _rows.Add(Heading(item.Name));
            var qty = Number("Quantity", Math.Clamp(item.Suggested, 1, int.MaxValue));
            var price = Number("Unit price", item.LastPrice ?? item.Cost ?? 0);
            var freight = Number("Line freight", 0);
            var discount = Number("Line discount", 0);
            lines.Add(() => new OrderLineInput(item.Id, Whole(qty, 1), Money(price), Money(freight), Money(discount)));
        }
        var expected = Field("Expected date (yyyy-MM-dd, optional)", null, 10);
        var notes = Field("Notes", null, 500);
        Submit("Create draft", t =>
        {
            DateOnly? date = null;
            if (!string.IsNullOrWhiteSpace(expected.Text))
            {
                if (!DateOnly.TryParseExact(expected.Text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                    throw new FormatException("Use yyyy-MM-dd for the expected date.");
                date = parsed;
            }
            return _operations.CreateAsync(new OrderInput(id, first.SupplierId!.Value, date, notes.Text,
                lines.Select(build => build()).ToArray()), t);
        });
    }
}
