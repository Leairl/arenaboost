namespace ArenaBoost.Server.Data;

// a customer's review of a completed ticket; at most one per ticket
public class Review
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    // the customer's name on the ticket when they wrote it
    public string AuthorName { get; set; } = "";
    // 1 to 5 stars
    public int Rating { get; set; }
    public string Body { get; set; } = "";
    // the coach on the ticket, so reviews can name who coached
    public long? CoachId { get; set; }
    // admins can hide a review from the site without deleting it
    public bool IsHidden { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
