using FSO.Content;
using FSO.Content.TS1;
using FSO.Files.Formats.IFF.Chunks;
using FSO.LotView.Components;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using FSO.Vitaboy;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// Changing a TS1 Sim's age: the heads that suit the new age, and rewriting the Sim's body
    /// strings (its appearance, saved in its character file when the game is saved).
    ///
    /// TS1 has no elder skeleton: an elder is an adult with an old head. A child growing up gets
    /// the adult skeleton, an adult body and outfits of its gender, and the adult walk.
    /// </summary>
    public static class AgeChange
    {
        //the old faces of TS1 and its expansion packs
        public static readonly string[] ELDER_HEADS =
        {
            "c004fa_gma1", "c012fa_gma2",
            "c007ma_gpa1", "c002ma_baldfat", "c010ma_baldbeard", "c202ma_oldgypsyman", "c207ma_oldtraveler",
        };

        //body strings
        private const int TYPE = 0, BODY = 1, HEAD = 2, AGE = 13, SKIN = 14;
        //other outfits: formal, swimwear, pyjamas, winter, high fashion (see VMTS1PurchasableOutfitHelper)
        private static readonly string[] OUTFIT_TYPES = { "f", "s", "l", "w", "h" };
        private static readonly int[] OUTFIT_INDEX = { 30, 31, 32, 33, 34 };

        public static STR BodyStrings(VMAvatar avatar) =>
            avatar.Object.Resource.Get<STR>(avatar.Object.OBJ.BodyStringID);

        public static bool IsFemale(VMAvatar avatar) => avatar.GetPersonData(VMPersonDataVariable.Gender) == 1;

        public static string Skin(VMAvatar avatar)
        {
            var skin = BodyStrings(avatar)?.GetString(SKIN)?.ToLowerInvariant() ?? "lgt";
            return (skin == "med" || skin == "drk") ? skin : "lgt";
        }

        public static bool HasElderHead(VMAvatar avatar)
        {
            var head = BodyStrings(avatar)?.GetString(HEAD) ?? "";
            var name = head.Split(',')[0].Trim().ToLowerInvariant();
            return ELDER_HEADS.Contains(name);
        }

        /// <summary>
        /// Adult heads of the Sim's gender that exist in its skin tone, as (head, texture).
        /// Elder: the old faces, or every adult head if none exists in this skin tone.
        /// </summary>
        public static List<Tuple<string, string>> Heads(VMAvatar avatar, bool elder)
        {
            var simtype = IsFemale(avatar) ? "fa" : "ma";
            var skin = Skin(avatar);
            var all = Valid(Content.Get().BCFGlobal.CollectionsByName["c"].ClothesByAvatarType[simtype], skin, true);
            var old = all.Where(x => ELDER_HEADS.Contains(x.Item1.ToLowerInvariant())).ToList();
            if (elder) return old.Count > 0 ? old : all;
            var young = all.Where(x => !ELDER_HEADS.Contains(x.Item1.ToLowerInvariant())).ToList();
            return young.Count > 0 ? young : all;
        }

        /// <summary>
        /// The items of a collection that have a texture in this skin tone, as (item, texture).
        /// "everyTexture": one entry per texture (a head can have several faces in a skin tone).
        /// </summary>
        private static List<Tuple<string, string>> Valid(IEnumerable<string> items, string skin, bool everyTexture = false)
        {
            var texnames = TextureNames();
            var result = new List<Tuple<string, string>>();
            foreach (var item in items.Distinct())
            {
                var prefix = ExtractID(item, skin).ToLowerInvariant();
                var matches = texnames.Where(y => y.StartsWith(prefix));
                foreach (var tex in everyTexture ? matches : matches.Take(1))
                    result.Add(new Tuple<string, string>(item, tex));
            }
            return result;
        }

        private static List<string> TexNames;
        /// <summary>Texture names without archive folder or extension, lower case.</summary>
        private static List<string> TextureNames()
        {
            if (TexNames == null)
                TexNames = ((TS1AvatarTextureProvider)Content.Get().AvatarTextures).GetAllNames()
                    .Select(x => RemoveExt(System.IO.Path.GetFileName(x.Replace('\\', '/'))).ToLowerInvariant())
                    .Distinct().ToList();
            return TexNames;
        }

        /// <summary>
        /// A random adult body for a child growing up, as (body, texture, handgroup texture).
        /// </summary>
        public static Tuple<string, string, string> RandomAdultBody(VMAvatar avatar, Random rand)
        {
            var simtype = (IsFemale(avatar) ? "fa" : "ma") + "fit";
            var col = Content.Get().BCFGlobal.CollectionsByName["b"];
            if (!col.ClothesByAvatarType.TryGetValue(simtype, out var bodies)) bodies = col.GeneralAvatarType(simtype.Substring(0, 2));
            var valid = Valid(bodies, Skin(avatar));
            if (valid.Count == 0) return null;
            var pick = valid[rand.Next(valid.Count)];
            var hgName = ("huao" + FindHG(pick.Item1)).ToLowerInvariant();
            var hg = (TextureNames().FirstOrDefault(y => y == hgName) ?? "huao" + Skin(avatar)).Substring(4);
            return new Tuple<string, string, string>(pick.Item1, pick.Item2, hg);
        }

        /// <summary>The body as an outfit, to preview it on the head carousel.</summary>
        public static Outfit BodyOutfit(Tuple<string, string, string> body, bool female)
        {
            var oft = new Outfit() { TS1AppearanceID = body.Item1 + ".apr", TS1TextureID = body.Item2 };
            oft.LiteralHandgroup = HandGroup(female ? 'f' : 'm', body.Item3);
            return oft;
        }

        private static HandGroup HandGroup(char code, string hg)
        {
            return new HandGroup()
            {
                TS1HandSet = true,
                LightSkin = new HandSet()
                {
                    LeftHand = new Hand()
                    {
                        Idle = new Gesture() { Name = "h" + code + "lo.apr", TexName = "huao" + hg },
                        Pointing = new Gesture() { Name = "h" + code + "lp.apr", TexName = "huap" + hg },
                        Fist = new Gesture() { Name = "h" + code + "lc.apr", TexName = "huac" + hg }
                    },
                    RightHand = new Hand()
                    {
                        Idle = new Gesture() { Name = "h" + code + "ro.apr", TexName = "huao" + hg },
                        Pointing = new Gesture() { Name = "h" + code + "rp.apr", TexName = "huap" + hg },
                        Fist = new Gesture() { Name = "h" + code + "rc.apr", TexName = "huac" + hg }
                    }
                }
            };
        }

        /// <summary>Gives the Sim a new head, now and in its character file.</summary>
        public static void SetHead(VMAvatar avatar, string head, string tex)
        {
            var strings = BodyStrings(avatar);
            if (strings == null) return;
            strings.SetString(HEAD, head + ",HEAD-HEAD=" + tex, STRLangCode.EnglishUS);
            avatar.HeadOutfit = new VMOutfitReference(strings, true);
            Content.Get().Neighborhood.AvatarChanged(avatar.Object.OBJ.GUID);
        }

        /// <summary>
        /// A child becomes an adult: adult skeleton, the given body and head, adult outfits of
        /// the same gender, adult hands and walk.
        /// </summary>
        public static void GrowUp(VMAvatar avatar, VMContext context, Tuple<string, string, string> body, string head, string headTex, Random rand)
        {
            var strings = BodyStrings(avatar);
            if (strings == null || body == null) return;
            var female = IsFemale(avatar);
            var skin = Skin(avatar);
            const STRLangCode en = STRLangCode.EnglishUS;

            strings.SetString(TYPE, "adult", en);
            strings.SetString(BODY, body.Item1 + ",BODY=" + body.Item2, en);
            strings.SetString(HEAD, head + ",HEAD-HEAD=" + headTex, en);
            strings.SetString(AGE, "27", en);

            var hand = female ? 'f' : 'm';
            var hg = body.Item3;
            strings.SetString(17, "H" + hand + "LO,HAND=huao" + hg, en);
            strings.SetString(18, "H" + hand + "RO,HAND=huao" + hg, en);
            strings.SetString(19, "H" + hand + "LP,HAND=huap" + hg, en);
            strings.SetString(20, "H" + hand + "RP,HAND=huap" + hg, en);
            strings.SetString(21, "H" + hand + "LC,HAND=huac" + hg, en);
            strings.SetString(22, "H" + hand + "RC,HAND=huac" + hg, en);

            //the other outfits: adult ones of the same gender
            var bodyType = (female ? "fa" : "ma") + "fit";
            for (int i = 0; i < OUTFIT_TYPES.Length; i++)
            {
                if (!Content.Get().BCFGlobal.CollectionsByName.TryGetValue(OUTFIT_TYPES[i], out var col)) continue;
                if (!col.ClothesByAvatarType.TryGetValue(bodyType, out var items))
                    items = col.GeneralAvatarType(bodyType.Substring(0, 2));
                var valid = Valid(items, skin);
                if (valid.Count == 0) continue;
                var pick = valid[rand.Next(valid.Count)];
                if (strings.Length > OUTFIT_INDEX[i]) strings.SetString(OUTFIT_INDEX[i], pick.Item1 + ",BODY=" + pick.Item2, en);
            }

            //the live Sim: adult skeleton, then its new clothes and walk
            avatar.SetPersonData(VMPersonDataVariable.PersonsAge, 27);
            avatar.SetAvatarType(strings);
            if (avatar.WorldUI is AvatarComponent comp) comp.Avatar = avatar.Avatar;
            avatar.SkinTone = avatar.SkinTone;
            avatar.DefaultSuits.Daywear = new VMOutfitReference(strings, false);
            avatar.BodyOutfit = avatar.DefaultSuits.Daywear;
            avatar.HeadOutfit = new VMOutfitReference(strings, true);
            avatar.InitBodyData(context);

            Content.Get().Neighborhood.AvatarChanged(avatar.Object.OBJ.GUID);
        }

        private static string FindHG(string item)
        {
            var ind = item.IndexOf('_');
            return ind != -1 ? item.Substring(ind) : item;
        }

        private static string RemoveExt(string item)
        {
            if (item == null) return null;
            var ind = item.LastIndexOf('.');
            return ind != -1 ? item.Substring(0, ind) : item;
        }

        private static string ExtractID(string item, string skin)
        {
            var ind = item.IndexOf('_');
            if (ind != -1) item = item.Substring(0, ind);
            return item + skin;
        }
    }
}
