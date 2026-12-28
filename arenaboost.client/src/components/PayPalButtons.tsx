import { useEffect, useRef, useState } from "react";
import type { PayPalConfigDto } from "../clients/ArenaBoost";
import { errorMessage, paymentClient } from "../api";

interface ButtonActions { resolve(): void; reject(): void }
interface Buttons { render(el: HTMLElement): Promise<void>; close(): Promise<void> }
interface PayPalSdk {
  Buttons(options: {
    style: object;
    onClick(data: unknown, actions: ButtonActions): void;
    createOrder(): Promise<string>;
    onApprove(data: { orderID: string }, actions: { restart(): void }): Promise<void>;
    onCancel(): void;
    onError(err: unknown): void;
  }): Buttons;
}
declare global { interface Window { paypal?: PayPalSdk } }

let sdk: Promise<PayPalSdk> | undefined;

// PayPal's own script, which has to come from paypal.com; loaded once, and only on pages with something to pay
function loadSdk({ clientId, sandbox }: PayPalConfigDto) {
  return sdk ??= new Promise<PayPalSdk>((resolve, reject) => {
    const script = document.createElement("script");
    script.src = `https://www.paypal.com/sdk/js?client-id=${encodeURIComponent(clientId!)}&currency=USD&intent=capture&components=buttons`
      + `&enable-funding=venmo&disable-funding=paylater,card,credit${sandbox ? "&buyer-country=US" : ""}`;
    script.onload = () => (window.paypal ? resolve(window.paypal) : reject(new Error("PayPal didn't load")));
    script.onerror = () => { script.remove(); reject(new Error("PayPal didn't load")); };
    document.head.append(script);
  }).catch((e) => { sdk = undefined; throw e; });
}

export interface PayPalHandlers {
  // false stops the button before PayPal's window opens
  check?: () => boolean;
  // the ticket to pay, and the order opened for it at PayPal
  start: () => Promise<{ trackingCode: string; orderId: string }>;
  onPaid: (trackingCode: string) => void;
  // closed without paying (no message), or it went wrong
  onStopped: (message?: string) => void;
}

// PayPal's and Venmo's own buttons. Venmo shows only to people in the US, on browsers it supports
export default function PayPalButtons({ config, disabled, sideBySide = false, ...handlers }: PayPalHandlers & {
  config: PayPalConfigDto;
  disabled: boolean;
  // PayPal and Venmo on one row, without the line above them
  sideBySide?: boolean;
}) {
  const box = useRef<HTMLDivElement>(null);
  const latest = useRef(handlers);
  const [failed, setFailed] = useState(false);
  useEffect(() => { latest.current = handlers; });

  useEffect(() => {
    let cancelled = false;
    let buttons: Buttons | undefined;
    let trackingCode = "";
    let problem: string | undefined;
    loadSdk(config).then((paypal) => {
      if (cancelled || !box.current) return;
      buttons = paypal.Buttons({
        // a row too narrow for both would leave Venmo out
        style: sideBySide && box.current.clientWidth >= 300
          ? { layout: "horizontal", tagline: false, shape: "rect", height: 48 }
          : { layout: "vertical", shape: "rect", height: 44, label: "pay" },
        onClick: (_, actions) => (latest.current.check?.() === false ? actions.reject() : actions.resolve()),
        createOrder: async () => {
          problem = undefined;
          try {
            const started = await latest.current.start();
            trackingCode = started.trackingCode;
            return started.orderId;
          } catch (e) {
            problem = errorMessage(e);
            throw e;
          }
        },
        onApprove: async ({ orderID }, actions) => {
          let tryAnother: boolean | undefined;
          try {
            tryAnother = (await paymentClient.capturePayPal({ trackingCode, orderId: orderID })).tryAnotherMethod;
          } catch (e) {
            latest.current.onStopped(errorMessage(e));
            return;
          }
          // the card or balance they picked was refused: PayPal's window opens again to pick another
          if (tryAnother) actions.restart();
          else latest.current.onPaid(trackingCode);
        },
        onCancel: () => latest.current.onStopped(),
        onError: () => latest.current.onStopped(problem ?? "PayPal ran into a problem. Try again, or pay by card."),
      });
      return buttons.render(box.current);
    }).catch(() => { if (!cancelled) setFailed(true); });
    return () => { cancelled = true; buttons?.close().catch(() => {}); };
  }, [config, sideBySide]);

  if (failed) return <p className="text-center text-xs text-white/60">PayPal and Venmo couldn't load. Refresh the page to try again.</p>;
  return (
    <div>
      {!sideBySide && (
        <p className="mb-3 flex items-center gap-3 text-xs text-white/60 before:h-px before:flex-1 before:bg-white/10 after:h-px after:flex-1 after:bg-white/10">
          or pay with
        </p>
      )}
      {/* a dark color scheme would give PayPal's frame a white background */}
      <div ref={box} inert={disabled} style={{ colorScheme: "light" }} className={`min-h-11 transition-opacity ${disabled ? "opacity-40" : ""}`} />
    </div>
  );
}
