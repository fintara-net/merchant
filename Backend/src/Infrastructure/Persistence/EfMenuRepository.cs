using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Menus;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfMenuRepository : IMenuRepository
{
    private readonly AppDbContext _dbContext;

    public EfMenuRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Menu menu, CancellationToken cancellationToken = default)
    {
        await _dbContext.Menus.AddAsync(menu, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Menu>> GetAllActiveAsync(CancellationToken cancellationToken = default)
    {
        return await _dbContext.Menus
            .Where(m => m.IsActive)
            .ToListAsync(cancellationToken);
    }
}
