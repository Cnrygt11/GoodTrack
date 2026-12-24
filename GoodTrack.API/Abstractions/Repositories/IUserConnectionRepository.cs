using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.Models;

namespace GoodTrack.API.Abstractions.Repositories;

public interface IUserConnectionRepository
{
    Task<List<UserConnection>> GetConnectionsByUserIdAsync(string userId, CancellationToken cancellationToken = default);
    Task<bool> AreConnectedAsync(string sellerId, string manufacturerId, CancellationToken cancellationToken = default);
    /// <summary>Üreticinin adı ve satıcıyla bağlantısı. Hesap kapalıysa veya üretici değilse null.</summary>
    Task<ManufacturerAccess?> FindManufacturerAsync(string sellerId, string manufacturerId, CancellationToken cancellationToken = default);

    Task SaveAsync(UserConnection connection, CancellationToken cancellationToken = default);
    Task DeleteAsync(string sellerId, string manufacturerId, CancellationToken cancellationToken = default);
}

public sealed record ManufacturerAccess(string Username, bool IsConnected);
