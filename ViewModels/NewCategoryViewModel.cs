using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;

namespace InventoryMobile.ViewModels;

public sealed partial class NewCategoryViewModel : ObservableObject
{
    public const int MaxNameLength = 80;
    public const string InvalidNameMessage = "Enter a category name of up to 80 characters.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCreate))]
    [NotifyPropertyChangedFor(nameof(HasValidationError))]
    [NotifyPropertyChangedFor(nameof(ShowValidationMessage))]
    private string? name;

    public bool CanCreate => IsValidName(Name);
    public bool HasValidationError => Name is not null && !CanCreate;
    public bool ShowValidationMessage => !CanCreate;

    internal static bool IsValidName([NotNullWhen(true)] string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength;
}
