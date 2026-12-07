import { Link } from "react-router";
import { Button, Flex, Heading, Text } from "@radix-ui/themes";

export default function NotFound() {
  return (
    <Flex direction="column" gap="3" align="start">
      <Heading size="6">Page not found</Heading>
      <Text color="gray">There's nothing at this address.</Text>
      <Button asChild variant="soft"><Link to="/">Back to services</Link></Button>
    </Flex>
  );
}
