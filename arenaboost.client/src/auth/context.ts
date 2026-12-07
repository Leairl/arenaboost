import { createContext, useContext } from "react";
import type { CurrentUserDto } from "../clients/ArenaBoost";

export interface Auth {
  // null until the first /Me call answers
  user: CurrentUserDto | null;
  setUser: (user: CurrentUserDto) => void;
  signOut: () => Promise<void>;
  // true when the signed-in user's role has any of these permissions
  can: (...permissions: string[]) => boolean;
}

export const AuthContext = createContext<Auth | null>(null);

export function useAuth(): Auth {
  const auth = useContext(AuthContext);
  if (!auth) throw new Error("useAuth must be used inside <AuthProvider>");
  return auth;
}
