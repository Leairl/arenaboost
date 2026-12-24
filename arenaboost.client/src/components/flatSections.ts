import { createContext, useContext } from "react";

// true inside a panel of its own (the customer's ticket page): sections drop their boxes and are separated by lines
export const FlatSections = createContext(false);
export const useFlatSections = () => useContext(FlatSections);
