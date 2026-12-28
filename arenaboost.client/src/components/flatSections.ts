import { createContext, useContext } from "react";

// true on a ticket's sheet (TicketSheet), which has its own margins: sections drop their boxes for a line under the title
export const FlatSections = createContext(false);
export const useFlatSections = () => useContext(FlatSections);
