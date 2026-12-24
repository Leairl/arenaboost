import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter, Route, Routes } from "react-router";
import { Theme } from "@radix-ui/themes";
import "@radix-ui/themes/styles.css";
import "./index.css";
import Layout from "./Layout";
import Home from "./pages/Home";
import PlaceOrder from "./pages/PlaceOrder";
import Matchmaking from "./pages/matchmaking/Matchmaking";
import Apply from "./pages/Apply";
import ReviewInvite from "./pages/ReviewInvite";
import TrackOrder from "./pages/TrackOrder";
import MyTickets from "./pages/MyTickets";
import Advertiser from "./pages/Advertiser";
import Coach from "./pages/Coach";
import Payouts from "./pages/Payouts";
import Profile from "./pages/Profile";
import NotFound from "./pages/NotFound";
import SignIn from "./pages/SignIn";
import SignUp from "./pages/SignUp";
import Policy from "./pages/Policy";
import ConfirmEmail from "./pages/ConfirmEmail";
import ForgotPassword from "./pages/ForgotPassword";
import ResetPassword from "./pages/ResetPassword";
import DeleteAccount from "./pages/DeleteAccount";
import Terms from "./pages/Terms";
import Privacy from "./pages/Privacy";
import Admin from "./pages/admin/Admin";
import TicketEvidence from "./pages/admin/TicketEvidence";
import AuthProvider from "./auth/AuthProvider";
import RequirePermission from "./auth/RequirePermission";
import { adminPermissions, P } from "./permissions";

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <Theme appearance="dark" accentColor="blue" grayColor="slate">
      <AuthProvider>
        <BrowserRouter>
          <Routes>
            <Route element={<Layout />}>
              <Route index element={<Home />} />
              <Route path="order" element={
                <RequirePermission guests anyOf={[P.ticketsCreate, P.ticketsCreateForCustomer, P.adminCustomTickets]}><PlaceOrder /></RequirePermission>} />
              <Route path="tickets" element={<RequirePermission anyOf={[P.ticketsViewOwn]}><MyTickets /></RequirePermission>} />
              <Route path="advertiser" element={
                <RequirePermission anyOf={[P.ticketsViewReferred]}><Advertiser /></RequirePermission>} />
              <Route path="coach" element={
                <RequirePermission anyOf={[P.ticketsViewOpen, P.ticketsViewAssigned]}><Coach /></RequirePermission>} />
              <Route path="admin" element={<RequirePermission anyOf={adminPermissions}><Admin /></RequirePermission>} />
              <Route path="admin/tickets/:code/evidence" element={
                <RequirePermission anyOf={[P.adminTickets]}><TicketEvidence /></RequirePermission>} />
              <Route path="profile" element={<RequirePermission><Profile /></RequirePermission>} />
              <Route path="payouts" element={<RequirePermission anyOf={[P.earningsView]}><Payouts /></RequirePermission>} />
              <Route path="matchmaking" element={<Matchmaking />} />
              <Route path="review/:token" element={<ReviewInvite />} />
              <Route path="apply/:role" element={<Apply />} />
              <Route path="track" element={<TrackOrder />} />
              <Route path="track/:code" element={<TrackOrder />} />
              <Route path="policy" element={<Policy />} />
              <Route path="terms" element={<Terms />} />
              <Route path="privacy" element={<Privacy />} />
              <Route path="confirm-email" element={<ConfirmEmail />} />
              <Route path="forgot-password" element={<ForgotPassword />} />
              <Route path="reset-password" element={<ResetPassword />} />
              <Route path="delete-account" element={<DeleteAccount />} />
              <Route path="signin" element={<SignIn />} />
              <Route path="signup" element={<SignUp />} />
              <Route path="*" element={<NotFound />} />
            </Route>
          </Routes>
        </BrowserRouter>
      </AuthProvider>
    </Theme>
  </StrictMode>,
);
