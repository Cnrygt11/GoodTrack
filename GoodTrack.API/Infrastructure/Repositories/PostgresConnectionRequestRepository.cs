using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Models;
using GoodTrack.API.Constants;

namespace GoodTrack.API.Infrastructure.Repositories;

public sealed class PostgresConnectionRequestRepository : IConnectionRequestRepository
{
    private readonly AppDbContext _context;

    public PostgresConnectionRequestRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<ConnectionRequest?> GetByIdAsync(string id)
    {
        return await _context.ConnectionRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
    }

    public async Task<List<ConnectionRequest>> GetIncomingPendingRequestsAsync(string receiverId)
    {
        return await _context.ConnectionRequests
            .AsNoTracking()
            .Where(r => r.ReceiverId == receiverId && r.Status == ConnectionRequestStatus.Pending)
            .ToListAsync();
    }

    public async Task<bool> HasPendingRequestAsync(string senderId, string receiverId)
    {
        return await _context.ConnectionRequests
            .AsNoTracking()
            .AnyAsync(r => r.SenderId == senderId && r.ReceiverId == receiverId && r.Status == ConnectionRequestStatus.Pending);
    }

    public async Task<List<ConnectionRequest>> GetSentRequestsAsync(string senderId)
    {
        return await _context.ConnectionRequests
            .AsNoTracking()
            .Where(r => r.SenderId == senderId)
            .ToListAsync();
    }

    public async Task AddAsync(ConnectionRequest request)
    {
        request.Id = Guid.NewGuid().ToString();
        _context.ConnectionRequests.Add(request);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Eklenemeyen kayıt izlenmeye devam ederse sonraki her SaveChanges onu yeniden eklemeyi dener.
            _context.Entry(request).State = EntityState.Detached;
            throw;
        }
    }

    public async Task<bool> TryResolveAsync(string id, string status)
        => await _context.ConnectionRequests
            .Where(r => r.Id == id && r.Status == ConnectionRequestStatus.Pending)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Status, status)) > 0;

    public async Task DeleteAsync(string id)
    {
        var request = await _context.ConnectionRequests.FindAsync(id);
        if (request != null)
        {
            _context.ConnectionRequests.Remove(request);
            await _context.SaveChangesAsync();
        }
    }
}
