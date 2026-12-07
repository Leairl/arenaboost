import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import type { CurrentUserDto } from "../clients/ArenaBoost";
import { accountClient } from "../api";
import { AuthContext } from "./context";

const signedOut: CurrentUserDto = { signedIn: false, email: "", displayName: "", role: "", permissions: [] };

export default function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<CurrentUserDto | null>(null);

  useEffect(() => {
    accountClient.me().then(setUser).catch(() => setUser(signedOut));
  }, []);

  const signOut = useCallback(async () => {
    await accountClient.logout().catch(() => {});
    setUser(signedOut);
  }, []);

  const value = useMemo(() => ({
    user,
    setUser,
    signOut,
    can: (...permissions: string[]) => permissions.some((p) => !!user?.permissions?.includes(p)),
  }), [user, signOut]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
