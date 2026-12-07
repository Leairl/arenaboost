import type { OrderStatus } from "./clients/ArenaBoost";

export const orderStatuses: OrderStatus[] = ["AwaitingPayment", "Open", "InProgress", "Completed", "Cancelled"];

export const statusColor: Record<OrderStatus, "amber" | "gray" | "blue" | "green" | "red"> = {
  AwaitingPayment: "amber",
  Open: "gray",
  InProgress: "blue",
  Completed: "green",
  Cancelled: "red",
};

export const statusLabel: Record<OrderStatus, string> = {
  AwaitingPayment: "Awaiting payment",
  Open: "Paid, waiting for a booster",
  InProgress: "In progress",
  Completed: "Completed",
  Cancelled: "Cancelled",
};
