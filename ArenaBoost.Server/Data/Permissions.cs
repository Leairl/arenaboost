namespace ArenaBoost.Server.Data;

public record PermissionInfo(string Name, string Group, string Description);

// what a role can do, like an IAM policy. Roles hold permissions as role claims of type "permission";
// endpoints check permissions with [HasPermission], never role names. Admin always has every permission.
public static class Permissions
{
    public const string ClaimType = "permission";

    public const string TicketsCreate = "tickets.create";
    public const string TicketsViewOwn = "tickets.view_own";
    public const string TicketsCreateForCustomer = "tickets.create_for_customer";
    public const string TicketsViewReferred = "tickets.view_referred";
    public const string TicketsMessage = "tickets.message";
    public const string TicketsViewOpen = "tickets.view_open";
    public const string TicketsRequest = "tickets.request";
    public const string TicketsViewAssigned = "tickets.view_assigned";
    public const string EarningsView = "earnings.view";
    public const string AdminTickets = "admin.tickets";
    public const string AdminServices = "admin.services";
    public const string AdminUsers = "admin.users";
    public const string AdminRoles = "admin.roles";
    public const string AdminReviews = "admin.reviews";

    public static readonly IReadOnlyList<PermissionInfo> All =
    [
        new(TicketsCreate, "Tickets", "Open a ticket for yourself and pay for it"),
        new(TicketsViewOwn, "Tickets", "See your own tickets"),
        new(TicketsCreateForCustomer, "Tickets", "Open a ticket for a customer who isn't on the site"),
        new(TicketsViewReferred, "Tickets", "See tickets you advertised (opened for a customer or referred)"),
        new(TicketsMessage, "Tickets", "Message the other people on your tickets"),
        new(TicketsViewOpen, "Coaching", "See open tickets waiting for a coach"),
        new(TicketsRequest, "Coaching", "Request to take an open ticket"),
        new(TicketsViewAssigned, "Coaching", "See tickets you're assigned to coach"),
        new(EarningsView, "Earnings", "See what you earn per ticket and in total"),
        new(AdminTickets, "Admin", "See every ticket, change status, approve coach requests"),
        new(AdminServices, "Admin", "Add and edit services"),
        new(AdminUsers, "Admin", "Change users' roles and decide role requests"),
        new(AdminRoles, "Admin", "Change which permissions each role has"),
        new(AdminReviews, "Admin", "Hide or show customer reviews"),
    ];

    public static bool Exists(string name) => All.Any(p => p.Name == name);

    // what each role starts with; admins can change these on the Roles tab
    public static readonly IReadOnlyDictionary<string, string[]> Defaults = new Dictionary<string, string[]>
    {
        [RoleNames.Buyer] = [TicketsCreate, TicketsViewOwn, TicketsMessage],
        [RoleNames.Coach] = [TicketsViewOpen, TicketsRequest, TicketsViewAssigned, EarningsView],
        [RoleNames.Advertiser] = [TicketsCreateForCustomer, TicketsViewReferred, TicketsMessage, EarningsView],
    };
}
