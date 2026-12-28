import { useSearchParams } from "react-router";
import { Flex, Tabs } from "@radix-ui/themes";
import { useAuth } from "../../auth/context";
import { P } from "../../permissions";
import AdminOrders from "./AdminOrders";
import AdminRoles from "./AdminRoles";
import AdminStatement from "./AdminStatement";
import AdminServices from "./AdminServices";
import AdminUsers from "./AdminUsers";
import AdminApplications from "./AdminApplications";
import AdminReviews from "./AdminReviews";
import AdminMatchmakingTab from "./AdminMatchmakingTab";
import PageHeader from "../../components/PageHeader";

export default function Admin() {
  const { can } = useAuth();
  const [search] = useSearchParams();
  const tabs = [
    { value: "tickets", label: "Tickets", show: can(P.adminTickets), el: <AdminOrders /> },
    { value: "statement", label: "Statement", show: can(P.adminTickets), el: <AdminStatement /> },
    { value: "services", label: "Services", show: can(P.adminServices), el: <AdminServices /> },
    { value: "applications", label: "Applications", show: can(P.adminUsers), el: <AdminApplications /> },
    { value: "users", label: "Users", show: can(P.adminUsers), el: <AdminUsers /> },
    { value: "reviews", label: "Reviews", show: can(P.adminReviews), el: <AdminReviews /> },
    { value: "matchmaking", label: "Matchmaking", show: can(P.adminMatchmaking), el: <AdminMatchmakingTab /> },
    { value: "roles", label: "Roles", show: can(P.adminRoles), el: <AdminRoles /> },
  ].filter((t) => t.show);

  return (
    <Flex direction="column" gap="4">
      <div className="print:hidden">
        <PageHeader eyebrow="Admin" title="Control panel" subtitle="Tickets, the business statement, services, applications, users, reviews, Matchmaking and what each role may do." />
      </div>
      {/* emails link straight to a tab, such as ?tab=matchmaking */}
      <Tabs.Root defaultValue={tabs.find((t) => t.value === search.get("tab"))?.value ?? tabs[0]?.value}>
        <Tabs.List className="print:hidden!">
          {tabs.map((t) => <Tabs.Trigger key={t.value} value={t.value}>{t.label}</Tabs.Trigger>)}
        </Tabs.List>
        {tabs.map((t) => <Tabs.Content key={t.value} value={t.value} className="pt-4">{t.el}</Tabs.Content>)}
      </Tabs.Root>
    </Flex>
  );
}
