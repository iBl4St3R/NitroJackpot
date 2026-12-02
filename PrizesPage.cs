// PrizesPage.cs
// Strona nagród nitrojackpot.com/prizes (economy.md 5): scena z kurtynami i reflektorem, karta każdej nagrody z miniaturą auta,
// terminem odbioru i przyciskiem CLAIM. Po spawnie i sprawdzeniu auta: pieczątka CLAIMED!, przycisku już nie ma (zasada 6).

using System;
using System.Linq;
using BlastCoreOS;
using CMS2026UITKFramework;
using UnityEngine;

namespace NitroJackpot
{
    internal static class PrizesPage
    {
        public static float Build(UIPanel panel, BlastCoreWebPageContext ctx, object root, float cx, float cw, float y, Action<string, bool> flash)
        {
            // Scena: tło, kurtyny po bokach, reflektor, tytuł.
            const float stageH = 220f;
            var stage = NJUi.Box(root, cx, y, cw, stageH, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
            NJUi.Picture(stage, "prize/stage_bg.png", 0f, 0f, cw, stageH, ScaleMode.ScaleAndCrop);
            NJUi.Box(stage, 0f, 0f, cw, stageH, new Color(0.05f, 0.02f, 0.09f, 0.35f));
            var spot = NJUi.Picture(stage, "prize/spotlight.png", cw / 2f - 200f, -10f, 400f, stageH + 10f, ScaleMode.StretchToFill, new Color(1f, 0.9f, 0.6f, 1f));
            NJAnim.Pulse(spot, 4f, 0.35f, 0.7f);
            NJUi.Picture(stage, "prize/curtain_left.png", 0f, 0f, cw * 0.2f, stageH, ScaleMode.StretchToFill);
            NJUi.Picture(stage, "prize/curtain_right.png", cw * 0.8f, 0f, cw * 0.2f, stageH, ScaleMode.StretchToFill);
            NJUi.Label(panel, stage, "YOUR PRIZES", 0f, 60f, cw, 60f, NJUi.Gold, 44, true, TextAnchor.MiddleCenter, false, true);
            NJUi.Label(panel, stage, $"Cars are delivered to your garage parking. Claim within {Prizes.ClaimDays} game days.", 0f, 122f, cw, 30f, NJUi.Text, 16, false, TextAnchor.MiddleCenter, false, true);
            y += stageH + 24f;

            if (!NJWallet.Loaded)
            {
                NJUi.Label(panel, root, "Loading your casino account...", cx, y, cw, 60f, NJUi.Text, 20, true, TextAnchor.MiddleCenter);
                return y + 60f;
            }
            Prizes.RefreshExpiry();
            var list = Prizes.All.OrderBy(p => p.Status).ThenByDescending(p => p.WonDay).ToList();
            if (list.Count == 0)
            {
                var box = NJUi.Box(root, cx, y, cw, 150f, NJUi.Panel, 16f, NJUi.PanelLine, 1f);
                NJUi.Label(panel, box, "No prizes yet.", 0f, 22f, cw, 36f, NJUi.Text, 22, true, TextAnchor.MiddleCenter);
                NJUi.Label(panel, box, "Hit three cars on Nitro Reels to win the car of the week.", 0f, 58f, cw, 28f, NJUi.TextDim, 16, false, TextAnchor.MiddleCenter);
                NJUi.Button(panel, ctx, box, "PLAY NITRO REELS", cw / 2f - 120f, 94f, 240f, 44f, NJUi.ButtonKind.Gold, 16, () => ctx.Navigate(NJSite.Host + "/slots"));
                return y + 150f;
            }

            const float cardH = 190f;
            foreach (var p in list)
            {
                var card = NJUi.Box(root, cx, y, cw, cardH, NJUi.Panel, 16f, p.Status == PrizeStatus.Pending ? NJUi.Gold : NJUi.PanelLine, p.Status == PrizeStatus.Pending ? 2f : 1f);
                // Bilet z miniaturą auta.
                float tw = Math.Min(360f, cw * 0.34f);
                var ticket = NJUi.Box(card, 16f, 16f, tw, cardH - 32f, NJUi.Clear);
                NJUi.Picture(ticket, "prize/ticket.png", 0f, 0f, tw, cardH - 32f, ScaleMode.StretchToFill);
                if (!NJUi.Sprite(ticket, CarPool.Thumbnail(p.CarId, p.Version), tw * 0.22f, 14f, tw * 0.66f, cardH - 60f)) NJUi.Picture(ticket, "slots/sym_car_generic.png", tw * 0.22f, 14f, tw * 0.66f, cardH - 60f, ScaleMode.ScaleToFit);

                float tx = tw + 40f, txw = cw - tx - 260f;
                NJUi.Label(panel, card, p.Name, tx, 22f, txw, 34f, NJUi.Text, 24, true);
                NJUi.Label(panel, card, $"Car jackpot from Nitro Reels. Worth {NJUi.N(p.Value)} CR.", tx, 58f, txw, 24f, NJUi.TextDim, 15);
                int left = Prizes.DaysLeft(p);
                string status = p.Status switch
                {
                    PrizeStatus.Claimed => "Delivered to your garage.",
                    PrizeStatus.Expired => "Not claimed in time.",
                    _ => left < 0 ? "Claim it soon." : left == 0 ? "Last day to claim it!" : $"Claim within {left} day{(left == 1 ? "" : "s")}.",
                };
                NJUi.Label(panel, card, status, tx, 90f, txw, 28f, p.Status == PrizeStatus.Pending ? (left == 0 ? NJUi.Red : NJUi.Gold) : NJUi.TextDim, 17, true);

                float bx = cw - 240f;
                if (p.Status == PrizeStatus.Pending)
                {
                    bool busy = Prizes.IsDelivering(p);
                    string hint = !NitroJackpotPlugin.InGarage ? "Go to your garage to claim it." : busy ? "The car is on its way..." : "Make sure there is a free parking place.";
                    NJUi.Label(panel, card, hint, tx, 122f, txw, 24f, NJUi.TextDim, 14);
                    NJUi.Button(panel, ctx, card, busy ? "DELIVERING..." : "CLAIM", bx, cardH / 2f - 32f, 210f, 64f, NJUi.ButtonKind.Gold, 24, () =>
                    {
                        if (Prizes.Claim(p, (ok, msg) => flash(msg, ok), out string m)) ctx.Refresh?.Invoke();
                        else flash(m, false);
                    }, busy || !NitroJackpotPlugin.InGarage);
                }
                else
                {
                    // Pieczątka zamiast przycisku: odebranego auta nie da się zespawnować drugi raz.
                    string stamp = p.Status == PrizeStatus.Claimed ? "prize/stamp_claimed.png" : "prize/stamp_expired.png";
                    var st = NJUi.MaskPicture(card, stamp, bx - 20f, 30f, 250f, 125f, p.Status == PrizeStatus.Claimed ? NJUi.Win : NJUi.Red);
                    if (st == null) NJUi.Label(panel, card, p.Status == PrizeStatus.Claimed ? "CLAIMED!" : "EXPIRED", bx, cardH / 2f - 30f, 210f, 60f, p.Status == PrizeStatus.Claimed ? NJUi.Win : NJUi.Red, 30, true, TextAnchor.MiddleCenter);
                }
                y += cardH + 16f;
            }
            return y;
        }
    }
}
