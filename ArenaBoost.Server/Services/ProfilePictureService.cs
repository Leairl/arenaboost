using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes profile_pictures: the picture a user puts on their profile, shown beside
// their LFG postings
public class ProfilePictureService(AppDbContext db, ILogger<ProfilePictureService> logger)
{
    public const int MaxBytes = 2 * 1024 * 1024;

    // where the picture is served; the upload time in the URL lets browsers cache it for good
    public static string? Url(long userId, DateTimeOffset? updatedAt) =>
        updatedAt is { } at ? $"/api/Account/Picture/{userId}?v={at.ToUnixTimeMilliseconds()}" : null;

    public async Task Upload(long userId, Stream content, long length)
    {
        if (length <= 0) throw new AccountException("Choose a picture to upload.");
        if (length > MaxBytes) throw new AccountException("Pictures can be up to 2 MB.");

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer);
        if (buffer.Length > MaxBytes) throw new AccountException("Pictures can be up to 2 MB.");
        var (type, data) = ImageFiles.Clean(buffer.ToArray())
            ?? throw new AccountException("That file isn't a PNG, JPEG or WebP picture.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null)
            ?? throw new AccountException("Please sign in again.");
        var now = DateTimeOffset.UtcNow;
        var row = await db.ProfilePictures.FirstOrDefaultAsync(p => p.UserId == userId);
        if (row is null) db.ProfilePictures.Add(row = new ProfilePicture { UserId = userId });
        row.ContentType = type;
        row.Data = data;
        row.UpdatedAt = now;
        user.PictureUpdatedAt = now;
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} uploaded a profile picture ({Bytes} bytes)", userId, data.Length);
    }

    // the user taking theirs down, an admin taking down one that doesn't belong on the board, or account deletion
    public async Task Remove(long userId)
    {
        await db.ProfilePictures.Where(p => p.UserId == userId).ExecuteDeleteAsync();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.PictureUpdatedAt, (DateTimeOffset?)null));
    }

    public Task<ProfilePicture?> Get(long userId) =>
        db.ProfilePictures.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId);

    // the picture time of each of these users, for showing them beside postings
    public async Task<Dictionary<long, DateTimeOffset?>> UpdatedAt(IEnumerable<long> userIds)
    {
        var ids = userIds.Distinct().ToList();
        return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.PictureUpdatedAt);
    }
}
