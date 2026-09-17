using TuteClass.Application.Services.Communication.Models;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Application.Services.Communication;

public sealed partial class CommunicationService
{
    public async Task<ChatUnreadSummaryDto> GetUnreadSummaryAsync(
        CancellationToken cancellationToken = default)
    {
        var userId = await GetRequiredUserIdAsync();
        var classes = await communicationRepository.GetUnreadSummaryAsync(userId, cancellationToken) ?? [];
        return new ChatUnreadSummaryDto(
            classes.Sum(item => item.UnreadCount),
            classes);
    }

    public async Task<ChatUserPreferencesDto> GetUserPreferencesAsync(
        CancellationToken cancellationToken = default)
    {
        var userId = await GetRequiredUserIdAsync();
        var stored = await communicationRepository.GetUserPreferencesAsync(userId, cancellationToken);
        return MapUserPreferences(stored);
    }

    public async Task<ChatUserPreferencesDto> UpdateUserPreferencesAsync(
        UpdateChatUserPreferencesInput input,
        CancellationToken cancellationToken = default)
    {
        var userId = await GetRequiredUserIdAsync();
        var stored = await communicationRepository.GetUserPreferencesAsync(userId, cancellationToken);
        if (stored is null)
        {
            stored = new ChatUserPreferences
            {
                UserId = userId,
                SoundEnabled = input.SoundEnabled,
                DoNotDisturb = input.DoNotDisturb
            };
            await communicationRepository.AddUserPreferencesAsync(stored, cancellationToken);
        }
        else
        {
            stored.SoundEnabled = input.SoundEnabled;
            stored.DoNotDisturb = input.DoNotDisturb;
        }

        await SaveChatGraphAsync(cancellationToken);
        return MapUserPreferences(stored);
    }

    private static ChatUserPreferencesDto MapUserPreferences(ChatUserPreferences? stored)
        => new(stored?.SoundEnabled ?? false, stored?.DoNotDisturb ?? false);
}
