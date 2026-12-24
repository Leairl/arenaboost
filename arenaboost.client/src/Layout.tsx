import { Link, NavLink, Outlet, useLocation, useNavigate } from "react-router";
import { Badge, Button, Container, DropdownMenu, Flex, Grid, IconButton, Text } from "@radix-ui/themes";
import classNames from "classnames";
import { useAuth } from "./auth/context";
import Logo from "./components/Logo";
import { adminPermissions, P } from "./permissions";
import { business } from "./legal/business";
import ScrollOnNavigate from "./components/ScrollOnNavigate";

interface NavItem {
  to: string;
  label: string;
  end?: boolean;
  // shown only when the user has one of these; always shown when absent
  anyOf?: string[];
}

const links: NavItem[] = [
  { to: "/", label: "Services", end: true },
  { to: "/tickets", label: "My tickets", anyOf: [P.ticketsViewOwn] },
  { to: "/advertiser", label: "Advertiser", anyOf: [P.ticketsViewReferred] },
  { to: "/coach", label: "Coach", anyOf: [P.ticketsViewOpen, P.ticketsViewAssigned] },
  { to: "/admin", label: "Admin", anyOf: adminPermissions },
  { to: "/track", label: "Track" },
];

// on the front page itself, the first links go to its sections
const homeLinks: NavItem[] = [
  { to: "/#services", label: "Services" },
  { to: "/#coaches", label: "Coaches" },
  ...links.slice(1),
];

export default function Layout() {
  const { user, can, signOut } = useAuth();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  // the front page draws its own full-width sections, and the header and footer match its look (pages/home.css)
  const home = pathname === "/";
  const nav = (home ? homeLinks : links).filter((l) => !l.anyOf || can(...l.anyOf));
  const canOrder = !user?.signedIn || can(P.ticketsCreate, P.ticketsCreateForCustomer);

  return (
    <div className={classNames("min-h-screen flex flex-col", home && "home")}>
      <ScrollOnNavigate />
      <header className={classNames("sticky top-0 z-50 border-b border-white/10 bg-[#0a0b10]/80 backdrop-blur-md",
        home && "hp hp-head", home && nav.length > 4 && "hp-many")}>
        <Container size="4" px="4" className={home ? "hp-bar" : undefined}>
          <Flex align="center" justify="between" py="3" gap="4" className="hp-row">
            <Flex align="center" gap="6" className="hp-left">
              <Logo />
              <nav className={home ? "hp-nav" : "hidden md:flex gap-1 items-center"} aria-label="Main">
                {nav.map((l) => (
                  <NavLink
                    key={l.to}
                    to={l.to}
                    end={l.end}
                    // links to sections of the front page aren't "the current page"
                    aria-current={home ? "false" : "page"}
                    className={({ isActive }) => home ? "" : classNames(
                      "text-sm font-medium px-3 py-1.5 rounded-md transition-colors",
                      isActive ? "text-white bg-white/10" : "text-white/65 hover:text-white hover:bg-white/5",
                    )}
                  >
                    {l.label}
                  </NavLink>
                ))}
              </nav>
            </Flex>

            <Flex align="center" gap="3" className={classNames("hp-acts", user?.signedIn && "is-signed-in")}>
              {home && user && !user.signedIn && <Link className="hp-signin" to="/signin">Sign in</Link>}
              {home && canOrder && <Link className="hp-btn hp-gold hp-sm" to="/order">Get coached</Link>}
              {!home && canOrder && (
                <Button asChild size="2" className="hidden! sm:inline-flex!">
                  <Link to="/order">Get coached</Link>
                </Button>
              )}
              {user?.signedIn ? (
                <DropdownMenu.Root>
                  <DropdownMenu.Trigger>
                    <Button variant="soft" color="gray" size="2">
                      {user.displayName} <DropdownMenu.TriggerIcon />
                    </Button>
                  </DropdownMenu.Trigger>
                  <DropdownMenu.Content align="end">
                    <DropdownMenu.Label>
                      <Flex gap="2" align="center">{user.email} <Badge size="1">{user.role}</Badge></Flex>
                    </DropdownMenu.Label>
                    <DropdownMenu.Item onSelect={() => navigate("/profile")}>Profile</DropdownMenu.Item>
                    {can(P.earningsView) && <DropdownMenu.Item onSelect={() => navigate("/payouts")}>Payouts</DropdownMenu.Item>}
                    {can(P.matchmakingUse) && <DropdownMenu.Item onSelect={() => navigate("/matchmaking")}>Matchmaking</DropdownMenu.Item>}
                    <DropdownMenu.Separator />
                    <DropdownMenu.Item onSelect={async () => { await signOut(); navigate("/"); }}>Sign out</DropdownMenu.Item>
                  </DropdownMenu.Content>
                </DropdownMenu.Root>
              ) : user && !home && (
                <Button asChild size="2" variant="soft" color="gray"><Link to="/signin">Sign in</Link></Button>
              )}
              {/* small screens: the nav links in a menu */}
              <div className={home ? "hp-menu" : "md:hidden"}>
                <DropdownMenu.Root>
                  <DropdownMenu.Trigger>
                    <IconButton variant="soft" color="gray" aria-label="Menu">
                      <svg width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.8">
                        <path d="M2 4h12M2 8h12M2 12h12" strokeLinecap="round" />
                      </svg>
                    </IconButton>
                  </DropdownMenu.Trigger>
                  <DropdownMenu.Content align="end">
                    {nav.map((l) => <DropdownMenu.Item key={l.to} onSelect={() => navigate(l.to)}>{l.label}</DropdownMenu.Item>)}
                    {home && user && !user.signedIn && <DropdownMenu.Item onSelect={() => navigate("/signin")}>Sign in</DropdownMenu.Item>}
                    {canOrder && <DropdownMenu.Item onSelect={() => navigate("/order")}>Get coached</DropdownMenu.Item>}
                  </DropdownMenu.Content>
                </DropdownMenu.Root>
              </div>
            </Flex>
          </Flex>
        </Container>
      </header>

      <main className="flex-1">
        {home ? <Outlet /> : (
          <Container size="4" px="4" py="8">
            <Outlet />
          </Container>
        )}
      </main>

      <Footer home={home} />
    </div>
  );
}

function Footer({ home }: { home: boolean }) {
  const columns = [
    { title: "Services", links: [{ to: "/", label: "All services" }, { to: "/order", label: "Open a ticket" }, { to: "/matchmaking", label: "Matchmaking" }, { to: "/track", label: "Track a ticket" }] },
    { title: "Account", links: [{ to: "/signin", label: "Sign in" }, { to: "/signup", label: "Create an account" }, { to: "/profile", label: "Profile" }] },
    { title: "Work with us", links: [{ to: "/apply/coach", label: "Become a coach" }, { to: "/apply/advertiser", label: "Become an advertiser" }] },
    { title: "Legal", links: [{ to: "/policy", label: "Service policy" }, { to: "/policy#refunds", label: "Cancellation and refunds" }, { to: "/terms", label: "Terms of use" }, { to: "/privacy", label: "Privacy policy" }] },
  ];
  return (
    <footer className={classNames("border-t border-white/10 bg-[#08090d]", home && "hp hp-foot")}>
      <Container size="4" px="4" py="9" className={home ? "hp-footbox" : undefined}>
        <Grid columns={{ initial: "1", sm: "2", md: "5" }} gap="6">
          <Flex direction="column" gap="3">
            <Logo />
            <a href={`mailto:${business.contactEmail}`} className="text-sm text-white/55 hover:text-white transition-colors break-all">
              {business.contactEmail}
            </a>
            <Text size="1" color="gray">{business.location}</Text>
            <Text size="1" color="gray">Prices in US dollars (USD). Secure payment through Stripe.</Text>
          </Flex>
          {columns.map((c) => (
            <Flex key={c.title} direction="column" gap="2">
              <Text size="2" weight="bold" className="hp-foottitle uppercase tracking-wider text-white/90">{c.title}</Text>
              {c.links.map((l) => (
                <Link key={l.label} to={l.to} className="text-sm text-white/55 hover:text-white transition-colors">{l.label}</Link>
              ))}
            </Flex>
          ))}
        </Grid>
        <div className="border-t border-white/10 mt-8 pt-6 flex flex-col md:flex-row gap-2 justify-between">
          <Text size="1" color="gray">© {new Date().getFullYear()} ConquestCoaching. All rights reserved.</Text>
          <Text size="1" color="gray" className="max-w-xl md:text-right">
            ConquestCoaching isn't affiliated with or endorsed by Blizzard Entertainment. World of Warcraft is a trademark of
            Blizzard Entertainment, Inc.
          </Text>
        </div>
      </Container>
    </footer>
  );
}
