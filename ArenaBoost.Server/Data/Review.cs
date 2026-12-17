namespace ArenaBoost.Server.Data;

// a customer's review: of a completed ticket (at most one per ticket), or through an invite link an admin sent to a
// customer we worked with off the site (one per invite)
public class Review
{
    public long Id { get; set; }
    public long? OrderId { get; set; }
    public long? InviteId { get; set; }
    // the customer's name on the ticket when they wrote it
    public string AuthorName { get; set; } = "";
    // 1 to 5 stars
    public int Rating { get; set; }
    public string Body { get; set; } = "";
    // the coach on the ticket, so reviews can name who coached (invited reviews name the coach on the invite)
    public long? CoachId { get; set; }
    // admins can hide a review from the site without deleting it
    public bool IsHidden { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

// a one-time link an admin sends to a customer who was served off the site (before launch, or by Discord), so they can
// review us. Only a hash of the link's token is stored; the link is shown once, when it's made.
public class ReviewInvite
{
    public long Id { get; set; }
    public string TokenHash { get; set; } = "";
    public string CustomerName { get; set; } = "";
    // what we did for them, in words, shown on the review: "3v3 coaching", "Gladiator pilot"
    public string ServiceName { get; set; } = "";
    public string? CoachName { get; set; }
    public long? CreatedById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}
