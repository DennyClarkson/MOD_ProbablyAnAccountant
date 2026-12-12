using System;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // A repair and an upgrade both require the same individually numbered
        // body and exactly one available unit from the identified source.
        Lot MaterialTarget(Part input, Part body)
        {
            if (input == null || input.Qty != 1 || (input.Account != A.Raw && input.Account != A.Goods)
                || input.RecyclerProgress.HasValue || body == null || body.Qty != 1 || input.Key == body.Key
                || !body.Key.StartsWith("item/", StringComparison.Ordinal)
                || (body.Account != A.Goods && body.Account != A.Equipment)
                || !Lots.TryGetValue(body.Key, out var target) || target.Qty != 1
                || target.Type != body.Type || target.Account != body.Account
                || !Lots.TryGetValue(input.Key, out var source) || source.Qty < 1
                || source.Type != input.Type || source.Account != input.Account) return null;
            return target;
        }

        internal bool Improve(Part input, Part body, int? volume = null, decimal liquid = 0)
        {
            var target = MaterialTarget(input, body);
            if (target == null) return false;

            // Establish the shell split at the pre-upgrade price. Later draws
            // can release contents, never the cost of enlarging the tank.
            bool estimated = false;
            var shell = target.Shell;
            if (volume.HasValue)
            {
                if (volume < 0 || body.Account != A.Goods) return false;
                shell = BeforeFill(body, volume == 0, liquid, out estimated);
                if (!shell.HasValue) return false;
            }
            if (body.Account == A.Equipment)
                Upgrade(Id("upgrade"), input, body.Key);
            else
                Record(Id("upgrade.item"), Kind.Move, Detail(new[] { input }) + " → " + body.Key, d =>
                {
                    var item = d.Get(body.Key);
                    decimal added = d.Take(input, A.Goods, out _);
                    item.Cost += added;
                    if (shell.HasValue) item.Shell = new BottleCost(shell.Value.Cost + added, shell.Value.Reserve);
                    d.E.Estimated |= estimated;
                    item.Estimated |= d.E.Estimated;
                    item.Missing |= d.E.Missing;
                });
            return true;
        }
    }
}
