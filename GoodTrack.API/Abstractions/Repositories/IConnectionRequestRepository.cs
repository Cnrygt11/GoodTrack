using GoodTrack.API.Models;

namespace GoodTrack.API.Abstractions.Repositories;

public interface IConnectionRequestRepository
{
    Task<ConnectionRequest?> GetByIdAsync(string id);
    Task<List<ConnectionRequest>> GetIncomingPendingRequestsAsync(string receiverId);
    Task<bool> HasPendingRequestAsync(string senderId, string receiverId);
    Task<List<ConnectionRequest>> GetSentRequestsAsync(string senderId);
    Task AddAsync(ConnectionRequest request);

    /// <summary>İstek hâlâ beklemedeyse durumunu değiştirir. Başka bir işlem önce davrandıysa dokunmaz ve false döner.</summary>
    Task<bool> TryResolveAsync(string id, string status);

    Task DeleteAsync(string id);
}
