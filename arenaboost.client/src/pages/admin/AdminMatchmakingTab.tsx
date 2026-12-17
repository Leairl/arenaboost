import { Flex } from "@radix-ui/themes";
import AdminMatchmakingSettings from "./AdminMatchmakingSettings";
import AdminMatchmaking from "./AdminMatchmaking";

// Admin → Matchmaking: the subscription's price, and the requests waiting for staff
export default function AdminMatchmakingTab() {
  return (
    <Flex direction="column" gap="5">
      <AdminMatchmakingSettings />
      <AdminMatchmaking />
    </Flex>
  );
}
