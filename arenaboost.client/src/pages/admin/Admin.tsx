import { Flex, Tabs } from "@radix-ui/themes";
import { useAuth } from "../../auth/context";
import { P } from "../../permissions";
import AdminOrders from "./AdminOrders";
import AdminRoles from "./AdminRoles";
import AdminServices from "./AdminServices";
import AdminUsers from "./AdminUsers";
import AdminReviews from "./AdminReviews";
import PageHeader from "../../components/PageHeader";

export default function Admin() {
  const { can } = useAuth();
  const tabs = [
    { value: "tickets", label: "Tickets", show: can(P.adminTickets), el: <AdminOrders /> },
    { value: "services", label: "Services", show: can(P.adminServices), el: <AdminServices /> },
    { value: "users", label: "Users", show: can(P.adminUsers), el: <AdminUsers /> },
    { value: "reviews", label: "Reviews", show: can(P.adminReviews), el: <AdminReviews /> },
    { value: "roles", label: "Roles", show: can(P.adminRoles), el: <AdminRoles /> },
  ].filter((t) => t.show);

  return (
    <Flex direction="column" gap="4">
      <PageHeader eyebrow="Admin" title="Control panel" subtitle="Tickets, services, users, reviews and what each role may do." />
      <Tabs.Root defaultValue={tabs[0]?.value}>
        <Tabs.List>
          {tabs.map((t) => <Tabs.Trigger key={t.value} value={t.value}>{t.label}</Tabs.Trigger>)}
        </Tabs.List>
        {tabs.map((t) => <Tabs.Content key={t.value} value={t.value} className="pt-4">{t.el}</Tabs.Content>)}
      </Tabs.Root>
    </Flex>
  );
}
