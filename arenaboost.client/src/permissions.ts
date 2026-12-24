// permission names from the server (Data/Permissions.cs); the server enforces them, the UI only hides what can't be used
export const P = {
  ticketsCreate: "tickets.create",
  ticketsViewOwn: "tickets.view_own",
  ticketsCreateForCustomer: "tickets.create_for_customer",
  ticketsViewReferred: "tickets.view_referred",
  ticketsMessage: "tickets.message",
  ticketsViewOpen: "tickets.view_open",
  ticketsRequest: "tickets.request",
  ticketsViewAssigned: "tickets.view_assigned",
  earningsView: "earnings.view",
  adminTickets: "admin.tickets",
  adminServices: "admin.services",
  adminUsers: "admin.users",
  adminRoles: "admin.roles",
  adminReviews: "admin.reviews",
  matchmakingUse: "matchmaking.use",
  adminMatchmaking: "admin.matchmaking",
  adminCustomTickets: "admin.custom_tickets",
} as const;

export const adminPermissions = [P.adminTickets, P.adminServices, P.adminUsers, P.adminRoles, P.adminReviews, P.adminMatchmaking];
