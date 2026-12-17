namespace ArenaBoost.Server.Data;

// the picture a user uploaded on their profile, shown beside their LFG postings. Kept in its own table so that
// loading users never loads the bytes.
public class ProfilePicture
{
    public long UserId { get; set; }
    public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; }
}
