using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.DTOs.Auth;
using GoodTrack.API.Models;
using GoodTrack.API.Constants;

namespace GoodTrack.API.Services;

public sealed class ConnectionService : IConnectionService
{
    private readonly IUserRepository _userRepository;
    private readonly IConnectionRequestRepository _connectionRequestRepository;
    private readonly IUserConnectionRepository _userConnectionRepository;
    private readonly ICatalogRepository _catalogRepository;
    private readonly INotificationService _notificationService;
    private readonly ITransactionRunner _transactionRunner;

    public ConnectionService(
        IUserRepository userRepository,
        IConnectionRequestRepository connectionRequestRepository,
        IUserConnectionRepository userConnectionRepository,
        ICatalogRepository catalogRepository,
        INotificationService notificationService,
        ITransactionRunner transactionRunner)
    {
        _userRepository = userRepository;
        _connectionRequestRepository = connectionRequestRepository;
        _userConnectionRepository = userConnectionRepository;
        _catalogRepository = catalogRepository;
        _notificationService = notificationService;
        _transactionRunner = transactionRunner;
    }

    public async Task<List<UserDto>> GetConnectionsAsync(string userId)
    {
        var connections = await _userConnectionRepository.GetConnectionsByUserIdAsync(userId);
        if (connections.Count == 0)
        {
            return new List<UserDto>();
        }

        var targetIds = connections
            .Select(c => c.SellerId == userId ? c.ManufacturerId : c.SellerId)
            .Distinct()
            .ToList();

        return await _userRepository.GetActiveSummariesAsync(targetIds);
    }

    public async Task RemoveConnectionAsync(string userId, string targetId)
    {
        // Katalog önce temizlenir: atama kalırsa bu ürünlere gelen Etsy siparişleri oluşturulamaz.
        await _catalogRepository.ClearManufacturerAsync(userId, targetId);
        await _userConnectionRepository.DeleteAsync(userId, targetId);

        // Real-time notification: connection removed
        await _notificationService.NotifyUsersAsync(new[] { userId, targetId }, SignalRMethods.ReceiveConnectionUpdate);
    }

    public async Task SendConnectionRequestAsync(string senderId, string senderUsername, string senderRole, string targetUsername)
    {
        var receiver = await _userRepository.GetByUsernameAsync(targetUsername.Trim().ToLower());
        if (receiver == null || receiver.DeactivatedAt != null)
        {
            throw new KeyNotFoundException("Kullanıcı bulunamadı!");
        }

        if (receiver.Id == senderId)
        {
            throw new ArgumentException("Kendinize bağlantı isteği gönderemezsiniz.");
        }

        // Bağlantı yalnızca bir satıcı ile bir üretici arasında kurulabilir.
        if (senderRole != Roles.Seller && senderRole != Roles.Mfr)
        {
            throw new ArgumentException("Yalnızca satıcı veya üretici hesapları bağlantı kurabilir.");
        }

        if (receiver.Role != Roles.Seller && receiver.Role != Roles.Mfr)
        {
            throw new ArgumentException("Yalnızca satıcı veya üretici hesaplarına bağlantı isteği gönderebilirsiniz.");
        }

        if (receiver.Role == senderRole)
        {
            var oppositeRoleText = (senderRole == Roles.Seller) ? "üretici" : "satıcı";
            throw new ArgumentException($"Sadece {oppositeRoleText} ekleyebilirsiniz.");
        }

        var areConnected = await _userConnectionRepository.AreConnectedAsync(senderId, receiver.Id);
        if (areConnected)
        {
            throw new ArgumentException("Bu kullanıcı zaten listenizde ekli.");
        }

        await EnsureNoPendingRequestAsync(senderId, receiver.Id);

        var connectionRequest = new ConnectionRequest
        {
            SenderId = senderId,
            SenderUsername = senderUsername,
            ReceiverId = receiver.Id,
            ReceiverUsername = receiver.Username,
            Status = ConnectionRequestStatus.Pending,
            CreatedAt = DateTime.UtcNow.ToString("o")
        };

        try
        {
            await _connectionRequestRepository.AddAsync(connectionRequest);
        }
        catch (DbUpdateException)
        {
            // Kontrol ile kayıt arasında aynı istek veya karşı tarafın isteği gelmiş olabilir (unique index). Başka bir hata yutulmaz.
            await EnsureNoPendingRequestAsync(senderId, receiver.Id);
            throw;
        }

        // Real-time notification: connection request sent
        await _notificationService.NotifyUsersAsync(new[] { receiver.Id, senderId }, SignalRMethods.ReceiveConnectionRequest);
    }

    private async Task EnsureNoPendingRequestAsync(string senderId, string receiverId)
    {
        if (await _connectionRequestRepository.HasPendingRequestAsync(senderId, receiverId))
        {
            throw new ArgumentException("Bu kullanıcıya zaten beklemede olan bir bağlantı isteği gönderdiniz.");
        }

        if (await _connectionRequestRepository.HasPendingRequestAsync(receiverId, senderId))
        {
            throw new ArgumentException("Bu kullanıcıdan size zaten gelen bir bağlantı isteği var. Lütfen gelen istekler bölümünden kabul edin.");
        }
    }

    public async Task<List<ConnectionRequestDto>> GetIncomingRequestsAsync(string receiverId)
    {
        var requests = await _connectionRequestRepository.GetIncomingPendingRequestsAsync(receiverId);
        return requests.Select(MapToConnectionRequestDto).ToList();
    }

    public async Task<List<ConnectionRequestDto>> GetSentRequestsAsync(string senderId)
    {
        var requests = await _connectionRequestRepository.GetSentRequestsAsync(senderId);
        return requests.Select(MapToConnectionRequestDto).ToList();
    }

    public async Task AcceptConnectionRequestAsync(string receiverId, string requestId)
    {
        // İstek ile bağlantı birlikte kaydedilir; bildirim kayıt kesinleştikten sonra gider.
        var senderId = await _transactionRunner.RunAsync(() => AcceptPendingRequestAsync(receiverId, requestId));
        if (senderId == null)
        {
            return;
        }

        // Real-time notification: connection request accepted (update both connections list and requests list)
        await _notificationService.NotifyUsersAsync(new[] { receiverId, senderId }, SignalRMethods.ReceiveConnectionUpdate);
        await _notificationService.NotifyUsersAsync(new[] { receiverId, senderId }, SignalRMethods.ReceiveConnectionRequest);
    }

    /// <summary>İsteği kabul edip gönderenin id'sini döner; istek daha önce kabul edildiyse null.</summary>
    private async Task<string?> AcceptPendingRequestAsync(string receiverId, string requestId)
    {
        var request = await _connectionRequestRepository.GetByIdAsync(requestId);
        if (request == null)
        {
            throw new KeyNotFoundException(Messages.Connection.RequestNotFound);
        }

        if (request.ReceiverId != receiverId)
        {
            throw new UnauthorizedAccessException("Bu isteği kabul etme yetkiniz yok.");
        }

        if (request.Status == ConnectionRequestStatus.Accepted)
        {
            return null; // Çift tıklama: istek zaten kabul edildi.
        }

        if (request.Status != ConnectionRequestStatus.Pending)
        {
            throw new ArgumentException(Messages.Connection.AlreadyProcessed);
        }

        var parties = await _userRepository.GetActiveSummariesAsync(new[] { receiverId, request.SenderId });
        var user = parties.Find(p => p.Id == receiverId);
        var sender = parties.Find(p => p.Id == request.SenderId);

        if (user == null || sender == null)
        {
            throw new KeyNotFoundException("Kullanıcılardan biri bulunamadı.");
        }

        // Katılımcıların tam olarak bir satıcı ve bir üretici olduğunu doğrula;
        // aksi halde (örn. admin hesabı) kendi kendine bağlantı oluşmasını engelle.
        string sellerId;
        string mfrId;
        if (user.Role == Roles.Seller && sender.Role == Roles.Mfr)
        {
            sellerId = user.Id;
            mfrId = sender.Id;
        }
        else if (user.Role == Roles.Mfr && sender.Role == Roles.Seller)
        {
            sellerId = sender.Id;
            mfrId = user.Id;
        }
        else
        {
            throw new ArgumentException("Bağlantı yalnızca bir satıcı ile bir üretici arasında kurulabilir.");
        }

        // Önce istek kilitlenir: aynı anda gelen ikinci kabul veya ret burada bekler ve isteği işlenmiş bulur.
        if (!await _connectionRequestRepository.TryResolveAsync(requestId, ConnectionRequestStatus.Accepted))
        {
            var current = await _connectionRequestRepository.GetByIdAsync(requestId);
            if (current?.Status == ConnectionRequestStatus.Accepted)
            {
                return null;
            }

            throw new ArgumentException(Messages.Connection.AlreadyProcessed);
        }

        if (!await _userConnectionRepository.AreConnectedAsync(sellerId, mfrId))
        {
            await _userConnectionRepository.SaveAsync(new UserConnection { SellerId = sellerId, ManufacturerId = mfrId });
        }

        return request.SenderId;
    }

    public async Task RejectConnectionRequestAsync(string receiverId, string requestId)
    {
        var request = await _connectionRequestRepository.GetByIdAsync(requestId);
        if (request == null)
        {
            throw new KeyNotFoundException(Messages.Connection.RequestNotFound);
        }

        if (request.ReceiverId != receiverId)
        {
            throw new UnauthorizedAccessException("Bu isteği reddetme yetkiniz yok.");
        }

        if (request.Status != ConnectionRequestStatus.Pending)
        {
            throw new ArgumentException(Messages.Connection.AlreadyProcessed);
        }

        if (!await _connectionRequestRepository.TryResolveAsync(requestId, ConnectionRequestStatus.Rejected))
        {
            throw new ArgumentException(Messages.Connection.AlreadyProcessed);
        }

        // Real-time notification: connection request rejected
        await _notificationService.NotifyUsersAsync(new[] { receiverId, request.SenderId }, SignalRMethods.ReceiveConnectionRequest);
    }

    public async Task DeleteConnectionRequestAsync(string userId, string requestId)
    {
        var request = await _connectionRequestRepository.GetByIdAsync(requestId);
        if (request == null)
        {
            throw new KeyNotFoundException(Messages.Connection.RequestNotFound);
        }

        if (request.SenderId != userId && request.ReceiverId != userId)
        {
            throw new UnauthorizedAccessException("Bu isteği silme yetkiniz yok.");
        }

        await _connectionRequestRepository.DeleteAsync(requestId);

        // Real-time notification: connection request log deleted
        await _notificationService.NotifyUsersAsync(new[] { userId }, SignalRMethods.ReceiveConnectionRequest);
    }

    private static ConnectionRequestDto MapToConnectionRequestDto(ConnectionRequest r) => new()
    {
        Id = r.Id,
        SenderId = r.SenderId,
        SenderUsername = r.SenderUsername,
        ReceiverId = r.ReceiverId,
        ReceiverUsername = r.ReceiverUsername,
        Status = r.Status,
        CreatedAt = r.CreatedAt
    };

}
