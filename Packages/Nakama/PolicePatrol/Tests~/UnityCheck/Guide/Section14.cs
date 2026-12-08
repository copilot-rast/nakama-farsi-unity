namespace GuideCheck.Section14
{
    using System.Collections.Generic;
    using System.Linq;
    using PolicePatrol.Sdk.Helicopters;
    using PolicePatrol.Sdk.Inventory;
    using UnityEngine;

    public sealed class HeliOwnership
    {
        public string Id;
        public int Speed;
        public int Maneuver;
        public int BodyPower;
        public int AntiBullet;
        public string Paint;
    }

    public sealed class HeliAdoptOnce
    {
        public void Send(List<HeliOwnership> owned, string selectedId)
        {
            var entries = owned.Select(h =>
            {
                var e = new HelicopterAdoptEntry { Id = h.Id, Paint = h.Paint };
                e.Levels[HelicopterSlots.Speed] = h.Speed;
                e.Levels[HelicopterSlots.Maneuver] = h.Maneuver;
                e.Levels[HelicopterSlots.Body] = h.BodyPower;
                e.Levels[HelicopterSlots.AntiBullet] = h.AntiBullet;
                return e;
            });

            HelicopterProvider.Adopt(entries, selectedId, r =>
            {
                if (!r.IsSuccess)
                {
                    Debug.LogWarning(r.Error.Code);
                    return;
                }

                if (r.Data.AlreadyAdopted || r.Data.IsOff)
                {
                    return;
                }

                foreach (var s in r.Data.Skipped)
                {
                    Debug.Log("not moved: " + s.Key + " " + s.Reason);
                }
            });
        }
    }

    public sealed class HeliGarage : MonoBehaviour
    {
        private HelicopterList _list;

        public void Load()
        {
            HelicopterProvider.List(r =>
            {
                if (!r.IsSuccess)
                {
                    Debug.LogWarning(r.Error.Code);
                    return;
                }

                _list = r.Data;
                foreach (var h in _list.Helicopters)
                {
                    var speed = h.Slot(HelicopterSlots.Speed);
                    Debug.Log(h.GameId + " " + h.Name.Get("fa") + " owned " + h.Owned + " unlocked " + h.Unlocked
                        + " speed " + speed?.Level + "/" + speed?.MaxLevel + " next " + speed?.Next?.Price?.Amount
                        + " total " + h.Stat(HelicopterStats.Speed)?.Total);
                }
            });
        }

        public void BuyOrUnlock(HelicopterView h)
        {
            if (!h.Unlocked && h.CanUnlockEarly)
            {
                HelicopterProvider.UnlockWithGem(h.Key, r => Load());
                return;
            }

            HelicopterProvider.Buy(h.Key, r =>
            {
                if (!r.IsSuccess && r.Error.Code == InventoryErrorCodes.LevelTooLow)
                {
                    Debug.Log("level " + h.UnlockLevel + " needed");
                }

                Load();
            });
        }

        public void Upgrade(HelicopterView h, string slot)
        {
            var next = h.Slot(slot)?.Next;
            if (next == null)
            {
                return;
            }

            HelicopterProvider.Buy(next.Key, r =>
            {
                if (!r.IsSuccess)
                {
                    switch (r.Error.Code)
                    {
                        case InventoryErrorCodes.PartHelicopterNotOwned:
                            Debug.Log("buy the helicopter first");
                            break;
                        case InventoryErrorCodes.RequiresItem:
                            Debug.Log("buy the level before this one first");
                            break;
                        case InventoryErrorCodes.NotEnough:
                            Debug.Log("not enough coin");
                            break;
                    }

                    return;
                }

                HelicopterProvider.Fit(next.Key, _ => Load());
            });
        }

        public void Paint(HelicopterView h, HelicopterPart paint)
        {
            if (paint.Free && h.PaintSlot?.Default == paint.Key)
            {
                if (!string.IsNullOrEmpty(h.Paint))
                {
                    HelicopterProvider.ResetPaint(h.Paint, _ => Load());
                }

                return;
            }

            if (paint.Owned)
            {
                HelicopterProvider.Fit(paint.Key, _ => Load());
                return;
            }

            HelicopterProvider.Buy(paint.Key, r =>
            {
                if (r.IsSuccess)
                {
                    HelicopterProvider.Fit(paint.Key, _ => Load());
                }
            });
        }

        public void Fly(HelicopterView h) => HelicopterProvider.Select(h.Key, _ => Load());
    }
}
