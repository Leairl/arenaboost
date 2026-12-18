import type { ReactNode } from "react";
import { Navigate, useLocation } from "react-router";
import { Callout, Text } from "@radix-ui/themes";
import { useAuth } from "./context";

// shows children only to signed-in users, and only with one of the permissions when any are given
export default function RequirePermission({ anyOf, guests, children }: { anyOf?: string[]; guests?: boolean; children: ReactNode }) {
  const { user, can } = useAuth();
  const location = useLocation();

  if (!user) return <Text color="gray">Loading…</Text>;
  // a page guests may look at asks them to sign in itself, when they act on it
  if (!user.signedIn && guests) return children;
  if (!user.signedIn) {
    return <Navigate to={`/signin?next=${encodeURIComponent(location.pathname + location.search)}`} replace />;
  }
  if (anyOf?.length && !can(...anyOf)) {
    return (
      <Callout.Root color="red" className="max-w-xl">
        <Callout.Text>Your account doesn't have access to this page.</Callout.Text>
      </Callout.Root>
    );
  }
  return children;
}
