namespace PermissionApp.Application.Features.Me;

public sealed record MenuItemResponse(
    Guid Id,
    string Name,
    string? Route,
    string? Icon,
    int SortOrder,
    IReadOnlyList<MenuItemResponse> Children
);
