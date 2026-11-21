using FSO.Client;
using FSO.Common.Utils;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.NetPlay.Model.Commands;
using SimiOS.Client.UI.Panels;
using SimiOS.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SimiOS.Client.Utils
{
    /// <summary>
    /// SimiOS casino (the user's design, 2026-11-20). Chips are bought from a cashier: a cash register (its
    /// clerk is the casino's staff), or the casino counter with a register on or next to it. A chip plays one
    /// round at the roulette or a slot machine, which pays simoleons at random (VMNetCasinoCmd draws the
    /// results). The Sim walks to the object first.
    /// </summary>
    public static class Casino
    {
        private static TS1GameScreen Screen;
        private static bool Subscribed;

        private static string Label(VMEntity obj) => obj?.MultitileGroup?.BaseObject?.Object?.OBJ?.ChunkLabel ?? obj?.Object?.OBJ?.ChunkLabel ?? "";
        //only the casino's cashier (TSO's register, named so in buy mode): the game's own registers sell their shop's goods
        private static bool IsRegister(VMEntity obj) => (obj?.MultitileGroup?.BaseObject ?? obj)?.Object?.OBJ?.GUID == FSO.Content.TS1.TSOImport.CasinoCashier;

        /// <summary>The casino cashier's name and description, in the game's language (buy mode, object info).</summary>
        public static bool IsCashier(uint guid) => guid == FSO.Content.TS1.TSOImport.CasinoCashier;
        public static string CashierName => Lang.Pick("Casino Cashier", "Caisse du casino", "Casino-Kasse", "Caja del casino", "Cassa del casinò", "Casinokassa", "Caixa do casino", "Kasinokassa");
        public static string CashierDescription => Lang.Pick(
            "The casino's cash register: Sims buy their chips here, for the roulette and the slot machines. Place it on or next to the casino counter.",
            "La caisse du casino : les Sims y achètent leurs jetons pour la roulette et les machines à sous. À poser sur le comptoir du casino ou à côté.",
            "Die Kasse des Casinos: Hier kaufen Sims ihre Jetons für Roulette und Spielautomaten. Auf oder neben die Casino-Theke stellen.",
            "La caja del casino: los Sims compran aquí sus fichas para la ruleta y las tragaperras. Colócala sobre el mostrador del casino o a su lado.",
            "La cassa del casinò: qui i Sim comprano le fiches per la roulette e le slot machine. Da mettere sul bancone del casinò o accanto.",
            "De kassa van het casino: hier kopen Sims hun fiches voor de roulette en de gokautomaten. Zet hem op of naast de casinobalie.",
            "A caixa do casino: os Sims compram aqui as fichas para a roleta e as slot machines. Coloque-a no balcão do casino ou ao lado.",
            "Kasinots kassa: här köper simmarna marker till roulette och spelautomater. Ställ den på eller bredvid kasinodisken.");
        private static bool IsCounter(VMEntity obj) => Label(obj).IndexOf("Counter - Casino", StringComparison.OrdinalIgnoreCase) >= 0;
        //only The Sims Online's casino games (imported, they have no game of their own in TS1): the expansions'
        //own slot machines (Superstar...) keep their own interactions, with no chips
        private static bool FromTSO(VMEntity obj) => (obj?.MultitileGroup?.BaseObject ?? obj)?.Object?.Resource?.TSOCode == true;
        private static bool IsRoulette(VMEntity obj) => FromTSO(obj) && Label(obj).IndexOf("Roulette", StringComparison.OrdinalIgnoreCase) >= 0;
        private static bool IsSlots(VMEntity obj) => FromTSO(obj) && Label(obj).IndexOf("Slot Machine", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>A casino counter is staffed when a cash register stands on it or beside it.</summary>
        private static bool Staffed(VM vm, VMEntity counter)
        {
            var p = counter.Position;
            return vm.Entities.Any(e => IsRegister(e) && e.Position.Level == p.Level
                && Math.Abs(e.Position.TileX - p.TileX) <= 2 && Math.Abs(e.Position.TileY - p.TileY) <= 2);
        }

        public static void AddPieEntries(TS1GameScreen screen, List<VMPieMenuInteraction> menu, VMEntity obj, VMEntity caller)
        {
            var sim = caller as VMAvatar;
            var vm = screen?.vm;
            if (sim == null || sim.IsPet || sim.IsChild || vm == null || obj == null) return;
            var family = screen.ActiveFamily ?? vm.TS1State?.CurrentFamily;
            if (family == null || !family.FamilyGUIDs.Contains(sim.Object.OBJ.GUID)) return;
            Subscribe(screen);
            var target = obj.MultitileGroup?.BaseObject ?? obj;
            var chips = VMNetCasinoCmd.ChipsOf(vm, sim);

            if (IsRegister(target) || (IsCounter(target) && Staffed(vm, target)))
            {
                foreach (var n in new[] { 20, 5 })
                {
                    var count = n;
                    menu.Insert(0, new VMPieMenuInteraction
                    {
                        Name = Lang.T("Jetons de casino/Acheter " + count + " (§" + count * VMNetCasinoCmd.CHIP_PRICE + ")", "Casino chips/Buy " + count + " (§" + count * VMNetCasinoCmd.CHIP_PRICE + ")"),
                        ClientAction = () => WalkThen(screen, sim, target, () => Send(screen, sim, VMNetCasinoCmd.CasinoAction.BuyChips, (short)count))
                    });
                }
            }
            else if (IsRoulette(target) || IsSlots(target))
            {
                var action = IsRoulette(target) ? VMNetCasinoCmd.CasinoAction.Roulette : VMNetCasinoCmd.CasinoAction.Slots;
                menu.Insert(0, new VMPieMenuInteraction
                {
                    Name = chips > 0
                        ? Lang.T("Jouer un jeton (" + chips + " restant" + (chips > 1 ? "s" : "") + ")", "Play a chip (" + chips + " left)")
                        : Lang.T("Jouer un jeton (achetez-en à la caisse)", "Play a chip (buy some at the cashier)"),
                    ClientAction = () =>
                    {
                        if (VMNetCasinoCmd.ChipsOf(vm, sim) <= 0) { Notify(screen, Lang.T("Casino", "Casino"), Lang.T("Il faut des jetons : achetez-en à la caisse du casino.", "You need chips: buy some at the casino's cashier.")); return; }
                        WalkThen(screen, sim, target, () => Send(screen, sim, action, 1));
                    }
                });
            }
        }

        private static void Send(TS1GameScreen screen, VMAvatar sim, VMNetCasinoCmd.CasinoAction action, short count)
        {
            screen.vm?.SendCommand(new VMNetCasinoCmd { ActorUID = sim.PersistID, Action = action, Count = count });
        }

        /// <summary>The Sim walks next to the object, then "then" runs (or after 25 s, if they can't get there).</summary>
        private static void WalkThen(TS1GameScreen screen, VMAvatar sim, VMEntity target, Action then)
        {
            var p = target.Position;
            var spots = new[] { new Microsoft.Xna.Framework.Point(1, 0), new Microsoft.Xna.Framework.Point(-1, 0), new Microsoft.Xna.Framework.Point(0, 1), new Microsoft.Xna.Framework.Point(0, -1) };
            var best = spots.OrderBy(d => Math.Pow(p.TileX + d.X - sim.Position.TileX, 2) + Math.Pow(p.TileY + d.Y - sim.Position.TileY, 2)).First();
            var dest = LotTilePos.FromBigTile((short)(p.TileX + best.X), (short)(p.TileY + best.Y), p.Level);
            screen.vm.SendCommand(new VMNetGotoCmd { Interaction = 0, ActorUID = sim.PersistID, x = dest.x, y = dest.y, level = dest.Level });
            var start = DateTime.Now;
            FSO.Common.Utils.Callback check = null;
            check = () =>
            {
                if (screen.vm == null || sim.Dead) return;
                var near = Math.Abs(sim.Position.TileX - p.TileX) <= 1 && Math.Abs(sim.Position.TileY - p.TileY) <= 1;
                if (near || (DateTime.Now - start).TotalSeconds > 25) then();
                else GameThread.SetTimeout(check, 300);
            };
            GameThread.SetTimeout(check, 500);
        }

        private static void Subscribe(TS1GameScreen screen)
        {
            Screen = screen;
            if (Subscribed) return;
            Subscribed = true;
            VMNetCasinoCmd.OnResult += (vm, sim, action, chipsLeft, money) =>
            {
                var s = Screen;
                if (s == null || s.vm != vm) return;
                GameThread.NextUpdate((st) => Report(s, sim, action, chipsLeft, money));
            };
        }

        private static void Report(TS1GameScreen screen, VMAvatar sim, VMNetCasinoCmd.CasinoAction action, int chipsLeft, int money)
        {
            var who = sim?.Name ?? "";
            string text;
            switch (action)
            {
                case VMNetCasinoCmd.CasinoAction.BuyChips:
                    text = money < 0
                        ? Lang.T(who + " a acheté des jetons pour §" + (-money) + ". Jetons : " + chipsLeft + ".", who + " bought chips for §" + (-money) + ". Chips: " + chipsLeft + ".")
                        : Lang.T("Pas assez d'argent pour ces jetons.", "Not enough money for these chips.");
                    break;
                default:
                    var game = action == VMNetCasinoCmd.CasinoAction.Roulette ? Lang.T("la roulette", "roulette") : Lang.T("la machine à sous", "the slot machine");
                    if (money >= 300) text = Lang.T("JACKPOT ! " + who + " gagne §" + money + " à " + game + " !", "JACKPOT! " + who + " wins §" + money + " at " + game + "!");
                    else if (money > 0) text = Lang.T(who + " gagne §" + money + " à " + game + ".", who + " wins §" + money + " at " + game + ".");
                    else text = Lang.T(who + " perd son jeton à " + game + ".", who + " loses the chip at " + game + ".");
                    text += Lang.T(" Jetons restants : " + chipsLeft + ".", " Chips left: " + chipsLeft + ".");
                    break;
            }
            Notify(screen, Lang.T("Casino", "Casino"), text);
        }

        private static void Notify(TS1GameScreen screen, string title, string text) { TestMode.Log("casino: " + text); screen.Notifications?.Add(title, text); }
    }
}
