using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoodTrack.API.Abstractions.Repositories;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Constants;
using GoodTrack.API.Models;

namespace GoodTrack.API.Services;

public sealed class UserDeletionService : IUserDeletionService
{
    private readonly IUserRepository _userRepository;

    public UserDeletionService(IUserRepository userRepository) => _userRepository = userRepository;

    public async Task<string> DeleteAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user == null || user.DeletedAt != null)
        {
            throw new KeyNotFoundException("Silinmek istenen kullanıcı bulunamadı.");
        }

        if (await _userRepository.HasOpenOrdersAsync(userId, cancellationToken))
        {
            throw new BusinessRuleException(Messages.Admin.UserHasOpenOrders);
        }

        var username = user.Username;
        await _userRepository.DeleteUserAsync(userId, cancellationToken);
        return username;
    }
}
