import { createContext, useContext } from "react";

// true inside a panel of its own (the customer's ticket page): sections drop their boxes and are separated by lines.
// "sheet" on a custom ticket's page, which has its own margins: only a line under each title
export const FlatSections = createContext<boolean | "sheet">(false);
export const useFlatSections = () => useContext(FlatSections);
