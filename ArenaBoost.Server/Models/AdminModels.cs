using System.ComponentModel.DataAnnotations;
using ArenaBoost.Server.Data;

namespace ArenaBoost.Server.Models;

// the fields an admin edits on a service
public class ServiceInput
{
    [Required, StringLength(80, MinimumLength = 1)]
    public string Game { get; set; } = "";

    [Required, StringLength(120, MinimumLength = 1)]
    public string Name { get; set; } = "";

    [StringLength(2000)]
    public string Description { get; set; } = "";

    public ServiceKind Kind { get; set; }

    [Range(0, 10000)]
    public int MinRating { get; set; }

    [Range(0, 10000)]
    public int MaxRating { get; set; }

    [Range(0, 1000)]
    public decimal PricePerPoint { get; set; }

    [Range(0, 10000)]
    public decimal PricePerHour { get; set; }

    public bool IsActive { get; set; }
}

// everything an admin sees about a ticket
public class AdminOrderDto : OrderStatusDto
{
    public string CustomerName { get; set; } = "";
    public string DiscordId { get; set; } = "";
    public string? Notes { get; set; }
    public string? StripePaymentIntentId { get; set; }
    // the payment in the Stripe dashboard
    public string? StripePaymentUrl { get; set; }
    public string? BuyerName { get; set; }
    public string? AdvertiserName { get; set; }
    public string? BoosterName { get; set; }
    public string? BoosterDiscordId { get; set; }
    public decimal AdvertiserEarning { get; set; }
    public decimal BoosterEarning { get; set; }
    public DateTimeOffset? DiscordGroupReadyAt { get; set; }
    public List<TicketRequestDto> Requests { get; set; } = [];
}

public class TicketRequestDto
{
    public long Id { get; set; }
    public string BoosterName { get; set; } = "";
    public string? BoosterDiscordId { get; set; }
    public TicketRequestStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class SetOrderStatusRequest
{
    public Guid TrackingCode { get; set; }
    public OrderStatus Status { get; set; }
}

public class TicketActionRequest
{
    public Guid TrackingCode { get; set; }
}

public class DecideRequestRequest
{
    public long RequestId { get; set; }
    public bool Approve { get; set; }
}

public class UserDto
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? DiscordId { get; set; }
    public string Role { get; set; } = "";
    public string? RequestedRole { get; set; }
    public string? ReferredBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class SetUserRoleRequest
{
    public long UserId { get; set; }

    [Required]
    public string Role { get; set; } = "";
}

public class PermissionDto
{
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public string Description { get; set; } = "";
}

public class RoleDto
{
    public string Name { get; set; } = "";
    // Admin can't be edited; it always has every permission
    public bool Editable { get; set; }
    public List<string> Permissions { get; set; } = [];
}

public class RolesDto
{
    public List<PermissionDto> Permissions { get; set; } = [];
    public List<RoleDto> Roles { get; set; } = [];
}

public class SetRolePermissionsRequest
{
    [Required]
    public string Role { get; set; } = "";
    public List<string> Permissions { get; set; } = [];
}
