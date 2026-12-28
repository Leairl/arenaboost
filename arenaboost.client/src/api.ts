import {
  AccountClient, AdminClient, ApplicationClient, CatalogClient, MatchmakingClient, OrderClient, PaymentClient, PayoutClient, ReviewClient, StatementClient, SwaggerException, TicketBoardClient,
} from "./clients/ArenaBoost";

// the SPA talks to the API only through the NSwag-generated clients
export const accountClient = new AccountClient();
export const adminClient = new AdminClient();
export const applicationClient = new ApplicationClient();
export const catalogClient = new CatalogClient();
export const matchmakingClient = new MatchmakingClient();
export const orderClient = new OrderClient();
export const paymentClient = new PaymentClient();
export const payoutClient = new PayoutClient();
export const reviewClient = new ReviewClient();
export const statementClient = new StatementClient();
export const ticketBoardClient = new TicketBoardClient();

// turns an API failure into a sentence to show the user
export function errorMessage(err: unknown): string {
  if (SwaggerException.isSwaggerException(err)) {
    if (err.status === 401) return "Please sign in first.";
    if (err.status === 403) return "Your account doesn't have access to that.";
    if (err.status === 404) return "Not found.";
    try {
      const body = JSON.parse(err.response);
      if (typeof body === "string") return body;
      if (body?.errors) return Object.values(body.errors as Record<string, string[]>).flat().join(" ");
      if (body?.title) return body.title;
    } catch {
      // plain-text body
    }
    if (err.response && err.status < 500) return err.response;
  }
  return "Something went wrong. Please try again.";
}

export const formatPrice = (n: number | undefined) =>
  (n ?? 0).toLocaleString(undefined, { style: "currency", currency: "USD" });
