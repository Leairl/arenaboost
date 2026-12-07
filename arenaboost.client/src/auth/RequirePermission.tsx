import type { ReactNode } from "react";
import { Navigate, useLocation } from "react-router";
import { Callout, Text } from "@radix-ui/themes";
import { useAuth } from "./context";

// shows children only to signed-in users, and only with one of the permissions when any are given
export default function RequirePermission({ anyOf, children }: { anyOf?: string[]; children: ReactNode }) {
  const { user, can } = useAuth();
  const location = useLocation();

  if (!user) return <Text color="gray">Loading…</Text>;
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
