import type { BoostService, ServiceKind } from "./clients/ArenaBoost";

// what a customer gets from each service. Rewards link to Wowhead; ratings and ids are from its guide
// https://www.wowhead.com/guide/collections/midnight-pvp-rewards-season-2. They change every PvP season:
// update SEASON and the lists below when a new one starts.

export const SEASON = "Midnight Season 2";

export interface RewardLink {
  text: string;
  href: string;
  icon: string;
  // the item's colour in the game; achievements have their own
  quality: "rare" | "epic" | "achievement" | "currency";
}

export interface Reward {
  // words and Wowhead links, in reading order
  parts: (string | RewardLink)[];
  // the rating that unlocks it
  rating?: number;
  elite?: boolean;
}

// icons come from Wowhead's image server
const icon = (name: string) => `https://wow.zamimg.com/images/wow/icons/large/${name}.jpg`;
const item = (id: number, text: string, iconName: string, quality: "rare" | "epic" = "epic"): RewardLink =>
  ({ text, href: `https://www.wowhead.com/item=${id}`, icon: icon(iconName), quality });
const achievement = (id: number, text: string, iconName = "achievement_featsofstrength_gladiator_10"): RewardLink =>
  ({ text: `${text}: ${SEASON}`, href: `https://www.wowhead.com/achievement=${id}`, icon: icon(iconName), quality: "achievement" });

// earned by reaching a rating this season, in any rated bracket
const RATING_REWARDS: Reward[] = [
  { rating: 1000, elite: true, parts: ["Elite set cloak and ", achievement(62926, "Combatant I")] },
  { rating: 1200, elite: true, parts: ["Elite set legs and bracers and ", achievement(62951, "Combatant II")] },
  { rating: 1400, elite: true, parts: ["Elite set gloves and boots and ", achievement(62927, "Challenger I")] },
  { rating: 1600, elite: true, parts: ["Elite set chest and belt and ", achievement(62952, "Challenger II")] },
  { rating: 1800, elite: true, parts: ["Elite set helm and shoulders and ", achievement(62928, "Rival I")] },
  { rating: 1950, parts: [item(275062, "Illusion: Venomcoil", "ability_creature_poison_04", "rare"), " and ", achievement(62911, "Rival II")] },
  {
    rating: 2100,
    parts: [
      item(272010, "Venomous Gladiator's Prestigious Cloak", "inv_cape_pvp12season2_d_01_blue"), " (Alliance) or ",
      item(272007, "Venomous Gladiator's Prestigious Cloak", "inv_cape_pvp12season2_d_01_red"), " (Horde) and ",
      achievement(62929, "Duelist"),
    ],
  },
  { rating: 2300, parts: ["\"The Elite\" seasonal title and ", achievement(62931, "Elite")] },
];

// what a climb unlocks: every reward above where it starts, up to where it ends
const climbRewards = (from: number, to: number) =>
  RATING_REWARDS.filter((r) => r.rating! > from && r.rating! <= to);

export const unlocksEliteSet = (rewards: Reward[]) => rewards.some((r) => r.elite);

export interface EliteSet {
  name: string;
  href: string;
  icon: string;
  // what the 3D preview wears: "slot-displayId" per piece, from the set's Wowhead page (its "View in 3D" button)
  pieces: string;
}

// each class's whole Elite set
export const ELITE_SETS: EliteSet[] = ([
  [278641, "Death Knight", "plate_raiddeathknight", "1-739756_3-739757_5-739718_6-739770_7-739764_8-739723_9-739721_10-739722_16-739724"],
  [278642, "Demon Hunter", "leather_raiddemonhunter", "1-740639_3-739359_5-739305_6-739334_7-739306_8-739335_9-739308_10-739309_16-739311"],
  [278643, "Druid", "leather_raiddruid", "1-747822_3-747761_6-744248_7-744247_8-744251_9-744249_10-744250_16-744252_20-747741"],
  [278644, "Evoker", "mail_raidevoker", "1-739572_3-739879_5-739574_6-739887_7-739533_8-739537_9-739535_10-739536_16-739538"],
  [278645, "Hunter", "mail_raidhunter", "1-730695_3-730530_5-730493_6-730714_7-730495_8-730499_9-730497_10-730498_16-730500"],
  [278646, "Mage", "cloth_raidmage", "1-743429_3-743465_6-743399_7-743398_8-743402_9-743400_10-743401_16-743403_20-743404"],
  [278647, "Monk", "leather_raidmonk", "1-730854_3-730873_5-730823_6-730865_7-732710_8-730828_9-730826_10-730827_16-730829"],
  [278648, "Paladin", "plate_raidpaladin", "1-743308_3-743277_5-743245_6-743291_7-743246_8-743250_9-743248_10-743249_16-743251"],
  [278649, "Priest", "cloth_raidpriest", "1-733440_3-733430_6-733252_7-733253_8-733254_9-733255_10-733256_16-733257_20-733251"],
  [278650, "Rogue", "leather_raidrogue", "1-734374_3-734375_5-734336_6-734541_7-734337_8-734341_9-734339_10-734377_16-734342"],
  [278651, "Shaman", "mail_raidshaman", "1-749454_3-749468_6-742747_7-742746_8-742750_9-742748_10-742749_16-742751_20-742743"],
  [278652, "Warlock", "cloth_raidwarlock", "1-732010_3-731998_6-732011_7-731980_8-731984_9-731982_10-731983_16-731985_20-731986"],
  [278653, "Warrior", "plate_raidwarrior", "1-731372_3-730431_5-730378_6-731210_7-730379_8-730383_9-730381_10-730382_16-730384"],
] as const).map(([id, name, art, pieces]) => ({
  name, pieces, href: `https://www.wowhead.com/item=${id}`, icon: icon(`inv_helm_${art}ulatek_d_01`),
}));

// Gladiator takes 2300 rating first, so it comes with everything up to there
const GLADIATOR: Reward[] = [
  { parts: [item(275302, "Venomous Gladiator's Goredrake", "inv_kaijugladiatormount_green"), " mount"] },
  { parts: [achievement(62930, "Gladiator"), " achievement"] },
  { elite: true, parts: ["The whole Elite PvP set for your class"] },
  { parts: RATING_REWARDS.find((r) => r.rating === 2100)!.parts.slice(0, 3).concat(" (Horde)") },
  { parts: [item(275062, "Illusion: Venomcoil", "ability_creature_poison_04", "rare")] },
  { parts: ["Every rank on the way, from ", achievement(62926, "Combatant I"), " to ", achievement(62931, "Elite")] },
];
const RANK_ONE: Reward[] = [
  { parts: [achievement(62922, "Venomous Gladiator", "achievement_featsofstrength_gladiator_07"), " achievement and its Rank 1 title"] },
];

const currency = (id: number, text: string, iconName: string): RewardLink =>
  ({ text, href: `https://www.wowhead.com/currency=${id}`, icon: icon(iconName), quality: "currency" });

// earned by playing rated games, whatever the rating
const PLAY_REWARDS: Reward[] = [
  { parts: [currency(1792, "Honor", "achievement_legionpvptier4"), " and ", currency(1602, "Conquest", "achievement_legionpvp2tier3"), " points as you play"] },
  { parts: ["Progress towards your ", item(103533, "Vicious Saddle", "achievement_bg_kill_on_mount")] },
];

const isThrees = (s: BoostService) => /3\s*v\s*3/i.test(s.name ?? "");

// a short opening paragraph on the order page; null when the list says it all
export function serviceIntro(s: BoostService): string | null {
  if (s.kind !== "Hourly") return null;
  return isThrees(s)
    ? "Team up with two of our coaches in 3v3 and climb while you learn. Get advice on matchups, comps and strategy as you play, with voice on Discord in every session."
    : "Queue 2v2 with one of our coaches and climb while you learn. Get advice on matchups, your partner's class and strategy as you play, with voice on Discord in every session.";
}

// everything a service earns in the game; from and to are a guaranteed climb's ratings
export function serviceRewards(s: BoostService, from: number, to: number): Reward[] {
  if (s.kind === "VodReview") return [];
  return [
    ...(s.kind === "GuaranteedRating" ? climbRewards(from, to) : titleRewards(s)),
    ...(s.kind === "Pilot" ? [] : PLAY_REWARDS),
  ];
}

// the rewards of the title a service is for, going by its name
function titleRewards(s: BoostService): Reward[] {
  if (s.kind !== "Pilot" && s.kind !== "Title") return [];
  if (/rank\s*1|\br1\b/i.test(s.name ?? "")) return RANK_ONE;
  return /glad/i.test(s.name ?? "") ? GLADIATOR : [];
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
      "Your coach breaks your play down in depth, and you can ask questions as you go.",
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
      "You play your own character and get feedback on a private Discord call.",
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
      "A level 90 character.",
      "Conquest or Honor PvP gear. There's no minimum, but better gear helps you win more games.",
    ],
  },
  {
    title: "Good to know",
    items: [
      "Hourly coaching doesn't guarantee a rating or title. How far you climb depends on your experience and the games you play.",
      "Not the right fit? Message us on your ticket and we'll find you another coach.",
      "Hours you haven't played are refunded if you cancel.",
    ],
  },
];

// more to read about a service under its list of what's included
export function serviceDetails(s: BoostService): DetailSection[] {
  if (s.kind === "VodReview") return VOD_DETAILS;
  if (s.kind === "Hourly") return hourlyDetails(isThrees(s));
  if (s.kind !== "Title" || !/glad/i.test(s.name ?? "")) return [];
  return [
    {
      title: "What Gladiator takes",
      items: [
        "Reach 2300 rating in 3v3, the Elite rank.",
        "Win 50 more 3v3 games while you hold that rank.",
        "Do both before the season ends. The mount is only available this season.",
      ],
    },
    {
      title: "How it works",
      items: [
        "We put a 3v3 team together around your class and spec.",
        "Your coaches reach out through the messages on your ticket and set times that best fit your schedule.",
        "You play your sessions together on a private Discord group call.",
      ],
    },
    {
      title: "What you need",
      items: [
        "A level 90 character.",
        "Conquest or Honor PvP gear.",
        "Time to play: 2300 rating and 50 wins take a number of sessions.",
      ],
    },
  ];
}

export const KIND_BENEFITS: Record<ServiceKind, string[]> = {
  GuaranteedRating: ["Coordinated in a private Discord group"],
  Hourly: ["Play alongside a vetted coach", "Insightful feedback as you play", "Pick any number of hours", "Coordinated in a private Discord group"],
  Title: ["You play your own account, start to finish", "Queue 3v3 with elite coaches who compete at the highest level of arena", "Feedback between games", "Coordinated in a private Discord group"],
  Pilot: ["A top coach plays on your account", "Account sharing through VPN services", "Updates in a private Discord group"],
  VodReview: ["A pro at the class and specialization you want to learn, with 3v3 Rank 1 titles or tournament experience across multiple seasons", "In-depth analysis of your own games", "One on one, on a private Discord call", "Ask anything about your play"],
};
