import type { ReactNode } from "react";
import { Link, Navigate, useLocation } from "react-router";
import { Button, Text } from "@radix-ui/themes";
import PageHeader from "../components/PageHeader";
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
      <>
        <PageHeader eyebrow="Account" title="No access" subtitle="Your account doesn't have access to this page." />
        <Button asChild size="3"><Link to="/#services">Back to services</Link></Button>
      </>
    );
  }
  return children;
}
