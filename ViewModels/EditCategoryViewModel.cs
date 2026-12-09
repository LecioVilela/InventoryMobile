using CommunityToolkit.Mvvm.ComponentModel;
using InventoryMobile.Models.Response;

namespace InventoryMobile.ViewModels;

public enum CategoryEditAction
{
    None,
    Rename,
    ToggleStatus
}

public sealed record CategoryEditResult(CategoryEditAction Action, string? Name = null);

public sealed partial class EditCategoryViewModel(CategoryItem category, string? draftName = null) : ObservableObject
{
    public const int MaxNameLength = NewCategoryViewModel.MaxNameLength;
    public const string InvalidNameMessage = NewCategoryViewModel.InvalidNameMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(HasValidationError))]
    [NotifyPropertyChangedFor(nameof(ShowValidationMessage))]
    private string? name = draftName ?? category.Name;

    public string StatusActionText { get; } = category.IsActive ? "Deactivate" : "Activate";
    public bool IsValid => NewCategoryViewModel.IsValidName(Name);
    public bool CanSave => IsValid && Name!.Trim() != category.Name;
    public bool HasValidationError => !IsValid;
    public bool ShowValidationMessage => !IsValid;
}
