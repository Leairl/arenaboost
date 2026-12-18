namespace ArenaBoost.Server.Data;

// the service policy customers agree to before paying; the page lives at /policy in the client.
// Change Version whenever the policy text changes, so each ticket records which wording was agreed to.
public static class ServicePolicy
{
    public const string Version = "2026-12-17.2";
}
