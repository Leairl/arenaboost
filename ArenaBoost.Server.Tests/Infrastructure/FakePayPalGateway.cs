using System.Net;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Http;

namespace ArenaBoost.Server.Tests.Infrastructure;

public enum CaptureFault
{
    None,
    // the card they picked at PayPal was refused
    InstrumentDeclined,
    Refused,
    // the money is taken, but the answer never arrives
    LostAnswer,
    // PayPal takes the request, then the payment itself is declined
    Declined,
    // PayPal is reviewing it
    Pending,
}

// PayPal in memory
public class FakePayPalGateway : IPayPalGateway
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, PayPalOrder> made = [];
    private readonly Dictionary<string, (string Id, decimal Amount)> refunds = [];
    private int next;

    public bool Enabled { get; set; }
    public bool Payouts { get; set; }
    public bool PayoutsEnabled => Enabled && Payouts;
    // what the next payout requests run into
    public Exception? PayoutFault { get; set; }
    // the batch is made, but the answer never arrives
    public bool PayoutLost { get; set; }
    private readonly Dictionary<string, (string Batch, PayPalPayoutRequest Request)> payouts = [];
    private readonly Dictionary<string, PayPalPayoutState> states = [];
    private readonly Dictionary<string, ChargeMoney> money = [];
    public int PayoutAsks { get; private set; }
    // the payouts really made
    public List<PayPalPayoutRequest> Sent { get { lock (gate) return payouts.Values.Select(p => p.Request).ToList(); } }
    public void SetMoney(string captureId, ChargeMoney m) { lock (gate) money[captureId] = m; }
    public void SetPayout(string batchId, PayPalPayoutState state) { lock (gate) states[batchId] = state; }
    public CaptureFault Fault { get; set; }
    public string Method { get; set; } = "paypal";
    public int Captures { get; private set; }
    public IReadOnlyCollection<decimal> Refunds { get { lock (gate) return refunds.Values.Select(r => r.Amount).ToList(); } }

    public void Reset()
    {
        lock (gate)
        {
            Enabled = true; Fault = CaptureFault.None; Method = "paypal"; Captures = 0;
            made.Clear(); refunds.Clear();
            Payouts = false; PayoutFault = null; PayoutLost = false; PayoutAsks = 0; payouts.Clear(); states.Clear(); money.Clear();
        }
    }

    public void Change(string orderId, Func<PayPalOrder, PayPalOrder> change) { lock (gate) made[orderId] = change(made[orderId]); }
    public PayPalOrder Order(string orderId) { lock (gate) return made[orderId]; }

    public Task<string> CreateOrder(Guid trackingCode, string reference, string item, string description, decimal amount)
    {
        lock (gate)
        {
            var id = $"PPO{Guid.NewGuid():N}"[..17];
            made[id] = new PayPalOrder(id, "APPROVED", trackingCode.ToString(), amount, "USD", null, null, Method, "Jamie Customer", "jamie@example.com");
            return Task.FromResult(id);
        }
    }

    public Task<PayPalOrder> GetOrder(string orderId)
    {
        lock (gate) return made.TryGetValue(orderId, out var o) ? Task.FromResult(o) : throw new PayPalException("No such order", HttpStatusCode.NotFound);
    }

    public async Task<PayPalCapture> Capture(string orderId)
    {
        // gives a racing request the chance to overlap
        await Task.Delay(20);
        lock (gate)
        {
            if (Fault == CaptureFault.InstrumentDeclined) return PayPalCapture.TryAnotherMethod;
            if (Fault == CaptureFault.Refused) return PayPalCapture.Refused;
            if (made[orderId].CaptureId is not null) return PayPalCapture.Taken;
            Captures++;
            made[orderId] = made[orderId] with
            {
                Status = "COMPLETED", CaptureId = $"CAP{Guid.NewGuid():N}"[..17],
                CaptureStatus = Fault switch { CaptureFault.Declined => "DECLINED", CaptureFault.Pending => "PENDING", _ => "COMPLETED" },
            };
            if (Fault == CaptureFault.LostAnswer) throw new PayPalException("timed out");
            return PayPalCapture.Taken;
        }
    }

    public Task<(string Id, string Status)> Refund(string captureId, decimal amount, string note, string key)
    {
        lock (gate)
        {
            if (!refunds.TryGetValue(key, out var refund)) refunds[key] = refund = ($"REF{++next}", amount);
            return Task.FromResult((refund.Id, "COMPLETED"));
        }
    }

    public Task<ChargeMoney?> GetMoney(string orderId, string captureId)
    {
        lock (gate) return Task.FromResult(money.GetValueOrDefault(captureId, new ChargeMoney(captureId, 5000, 224, 4776, "USD", null)))!;
    }

    public async Task<string> SendPayout(PayPalPayoutRequest request)
    {
        await Task.Delay(20);
        lock (gate)
        {
            PayoutAsks++;
            if (PayoutFault is not null) throw PayoutFault;
            if (!payouts.TryGetValue(request.Key, out var made))
                states[(payouts[request.Key] = made = ($"BATCH{Guid.NewGuid():N}"[..18], request)).Batch] = new(PayPalPayoutProgress.OnItsWay);
            if (PayoutLost) throw new PayPalException("timed out");
            return made.Batch;
        }
    }

    public Task<PayPalPayoutState> GetPayout(string batchId)
    {
        lock (gate) return Task.FromResult(states[batchId]);
    }

    public Task<bool> IsFromPayPal(string body, IHeaderDictionary headers) => Task.FromResult(headers["PAYPAL-TRANSMISSION-SIG"] == "good");
}
