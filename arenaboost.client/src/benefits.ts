import type { BoostService, ServiceKind } from "./clients/ArenaBoost";

// what a customer gets from each service, shown on the home and order pages

const isThrees = (s: BoostService) => /3\s*v\s*3/i.test(s.name ?? "");

// a short opening paragraph on the order page; null when the list says it all
export function serviceIntro(s: BoostService): string | null {
  if (s.kind === "VodReview") return "Get on a call with a coach, one on one, and go through your recorded games together.";
  if (s.kind !== "Hourly") return null;
  return isThrees(s)
    ? "Live 3v3 coaching. You play your own character, and two of our coaches play in your group with you, calling plays and explaining their decisions as you go, with voice on Discord."
    : "Live 2v2 coaching. You play your own character, and your coach plays in your group with you, calling plays and explaining their decisions as you go, with voice on Discord.";
}

export interface DetailSection {
  title: string;
  items: string[];
}

const VOD_DETAILS: DetailSection[] = [
  {
    title: "What your coach goes through with you",
    items: [
      "Positioning: where to stand, and when to move.",
      "Your damage rotation, and how to get more out of it.",
      "Opportunities most players don't notice or take advantage of.",
      "Communication with your team.",
      "When it's best to play offensively, and when to play defensively.",
    ],
  },
  {
    title: "How it works",
    items: [
      "You and your coach go through your games together on a private Discord call.",
      "Send links to your recordings with your ticket, or share your screen on the call.",
      "Your coach breaks your play down in depth, and you can ask questions as you go.",
    ],
  },
  {
    title: "Good to know",
    items: [
      "You pay for a coach's time and teaching. No rating, title or reward is promised.",
      "Cancel before your first session for a full refund. After that, hours you haven't used are refunded.",
    ],
  },
];

const hourlyDetails = (threes: boolean): DetailSection[] => [
  {
    title: "How it works",
    items: [
      "Pick your hours, and tell us your class, spec and goals in the notes.",
      threes
        ? "We put together two coaches whose classes make a strong comp with yours."
        : "We match you with a coach whose class pairs well with yours.",
      `Your ${threes ? "coaches reach" : "coach reaches"} out through the messages on your ticket and ${threes ? "set" : "sets"} times that best fit your schedule.`,
      `You play your own character, and your ${threes ? "coaches play" : "coach plays"} in your group with you, talking you through it on a private Discord call.`,
      "Every session is logged on your ticket with its date, length and screenshots of the call and the last game's result, for you to confirm.",
    ],
  },
  {
    title: "Who are our coaches?",
    items: [
      "Multi-Rank 1 players, including AWC competitors.",
      "Every coach is approved by our admins before they take a ticket.",
    ],
  },
  {
    title: "Requirements",
    items: [
      "A North American (NA) World of Warcraft account.",
      "A level 90 character.",
      "Conquest or Honor PvP gear. There's no minimum.",
    ],
  },
  {
    title: "Good to know",
    items: [
      "You pay for a coach's time and teaching. No rating, title or reward is promised; results depend on your play and the games you get.",
      "Our coaches never log in to your account.",
      "Not the right fit? Message us on your ticket and we'll find you another coach.",
      "Cancel before your first session for a full refund. After that, hours you haven't used are refunded.",
    ],
  },
];

// what the order page lists as included: 3v3 sessions have two coaches
export const serviceBenefits = (s: BoostService): string[] =>
  s.kind !== "Hourly" || !isThrees(s) ? KIND_BENEFITS[s.kind!]
    : KIND_BENEFITS.Hourly.map((b) => b.replace("a vetted coach", "two vetted coaches").replace("your coach", "your coaches"));

// more to read about a service under its list of what's included
export function serviceDetails(s: BoostService): DetailSection[] {
  if (s.kind === "VodReview") return VOD_DETAILS;
  if (s.kind === "Hourly") return hourlyDetails(isThrees(s));
  return [];
}

export const KIND_BENEFITS: Record<ServiceKind, string[]> = {
  Hourly: [
    "Live sessions played alongside a vetted coach",
    "Real-time shot-calling, with the reasoning behind each decision",
    "Personalized feedback on positioning, cooldowns and strategy",
    "Flexible scheduling, booked by the hour",
    "Private Discord channel for you and your coach",
  ],
  VodReview: [
    "One-on-one review with a coach experienced in your class and specialization",
    "In-depth analysis of your recorded matches",
    "Clear priorities for what to improve next",
    "Private Discord call, with time for your questions",
  ],
  // staff describe a custom ticket on the ticket itself
  Custom: ["Coaching agreed with our staff, described on your ticket", "Coordinated in a private Discord group"],
  // no longer sold; kept so older tickets and the admin list still have an entry
  GuaranteedRating: [],
  Title: [],
  Pilot: [],
};
