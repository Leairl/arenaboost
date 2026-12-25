import { Link } from "react-router";
import { Button } from "@radix-ui/themes";
import PageHeader from "../components/PageHeader";

export default function NotFound() {
  return (
    <>
      <PageHeader eyebrow="Error 404" title="Page not found" subtitle="There's nothing at this address." />
      <Button asChild size="3"><Link to="/#services">Back to services</Link></Button>
    </>
  );
}
