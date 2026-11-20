using System.Collections.Generic;
using System.IO;
using System.Linq;
using FSO.LotView.Model;
using FSO.SimAntics.Utils;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics.Marshals;
using FSO.SimAntics.Model;
using Microsoft.Xna.Framework;

namespace FSO.SimAntics.NetPlay.Model.Commands
{
    public class VMBlueprintRestoreCmd : VMNetCommandBodyAbstract
    {
        public byte[] XMLData;
        public short JobLevel = -1;
        public int FloorClipX;
        public int FloorClipY;
        public int FloorClipWidth;
        public int FloorClipHeight;
        public int OffsetX;
        public int OffsetY;
        public int TargetSize;
        public bool IffData;

        public override bool AcceptFromClient { get { return false; } }

        public override bool Execute(VM vm)
        {
            //the client should ignore these. Can be sent before state sync when joining job lots (by accident)
            if (!vm.BlueprintRestore) return true;

            vm.SetGlobalValue(11, JobLevel); //set job level beforehand 

            if (IffData)
            {
                var iff = new IffFile();

                using (var stream = new MemoryStream(XMLData))
                {
                    iff.Read(stream);
                }

                var fsov = iff.List<FSOV>()?.FirstOrDefault();

                if (fsov != null)
                {
                    //A family can be assigned immediately before an empty lot is restored. Keep
                    //that assignment across vm.Load; the serialized virgin lot has no family yet.
                    var activeFamily = vm.TS1State?.CurrentFamily;
                    var marshal = new VMMarshal();
                    using (var read = new BinaryReader(new MemoryStream(fsov.Data)))
                        marshal.Deserialize(read);
                    vm.Load(marshal);
                    if (activeFamily != null) vm.TS1State?.ActivateFamily(vm, activeFamily);

                    //SimiOS-generated lots contain original architecture rather than borrowed
                    //objects. Complete their TS1 street frontage at runtime with the normal
                    //landmarks and portals (residential/community use different street phones).
                    if (marshal.TS1 && (marshal.Entities?.Length ?? 0) == 0
                        && vm.GlobalState?.Length > 251 && vm.GlobalState[250] == 0x5A5B)
                    {
                        AddGeneratedLotLandmarks(vm, vm.GlobalState[251] == 1);
                    }
                }
                else
                {
                    //var activator = new VMTS1Activator(vm, vm.Context.World, JobLevel);
                    var activator = new VMTS1ActivatorNew(vm, JobLevel);
                    activator.LoadFromIff(iff);
                }

                var entClone = new List<VMEntity>(vm.Entities);

                foreach (var nobj in entClone)
                {
                    nobj.ExecuteEntryPoint(2, vm.Context, true);
                }

                vm.TS1State.VerifyFamily(vm);
            }
            else
            {
                XmlHouseData lotInfo;
                using (var stream = new MemoryStream(XMLData))
                {
                    lotInfo = XmlHouseData.Parse(stream);
                }

                var activator = new VMWorldActivator(vm, vm.Context.World);
                activator.FloorClip = new Microsoft.Xna.Framework.Rectangle(FloorClipX, FloorClipY, FloorClipWidth, FloorClipHeight);
                activator.Offset = new Microsoft.Xna.Framework.Point(OffsetX, OffsetY);
                activator.TargetSize = TargetSize;
                activator.LoadFromXML(lotInfo);
            }

            return true;
        }

        private static void AddGeneratedLotLandmarks(VM vm, bool community)
        {
            var width = vm.Context.Architecture.Width;
            var height = vm.Context.Architecture.Height;
            var center = (short)(width / 2);
            var pavement = (short)(height - 11); //the pavement row next to the road (stock TS1 street profile)

            //an empty lot: only the mailbox and the phone, just behind the pavement
            //(the TS1 mailbox differs between editions, hence the compatible fallback)
            if (!TryCreate(vm, 0xEF121974, center - 2, pavement - 2, Direction.NORTH))
                TryCreate(vm, 0x1D95C9B0, center - 2, pavement - 2, Direction.NORTH);
            //a free-standing phone booth (TS1's neighbourhood booth, else the plain one): no wall needed
            if (!TryCreate(vm, 0x8613A26A, center + 2, pavement - 2, Direction.NORTH))
                TryCreate(vm, 0x74E7FFA9, center + 2, pavement - 2, Direction.NORTH);

            //Vehicle and pedestrian portals are part of a normal TS1 frontage even though they
            //are not visible furniture. They make carpools, taxis and visitors use the new road.
            TryCreate(vm, 0x865A6812, center, pavement + 3, Direction.EAST);
            TryCreate(vm, 0xD564C66B, center - 5, pavement + 3, Direction.EAST);
            TryCreate(vm, 0x81E6BEF9, center, pavement, Direction.NORTH);
            TryCreate(vm, 0x23BC2034, 5, pavement, Direction.NORTH);
            TryCreate(vm, 0x4E57C380, (short)(width - 7), pavement, Direction.NORTH);
        }

        private static bool TryCreate(VM vm, uint guid, int x, int y, Direction direction)
        {
            try
            {
                var result = vm.Context.CreateObjectInstance(guid,
                    LotTilePos.FromBigTile((short)x, (short)y, 1), direction, false);
                return result != null && result.Objects.Count > 0;
            }
            catch { return false; }
        }

        public override bool Verify(VM vm, VMAvatar caller)
        {
            return !FromNet;
        }

        #region VMSerializable Members

        public override void SerializeInto(BinaryWriter writer)
        {
            if (XMLData == null) writer.Write(0);
            else
            {
                writer.Write(XMLData.Length);
                writer.Write(XMLData);
                writer.Write(JobLevel);

                writer.Write(FloorClipX);
                writer.Write(FloorClipY);
                writer.Write(FloorClipWidth);
                writer.Write(FloorClipHeight);
                writer.Write(OffsetX);
                writer.Write(OffsetY);
                writer.Write(TargetSize);
            }
        }

        public override void Deserialize(BinaryReader reader)
        {
            int length = reader.ReadInt32();
            XMLData = reader.ReadBytes(length);
            JobLevel = reader.ReadInt16();

            FloorClipX = reader.ReadInt32();
            FloorClipY = reader.ReadInt32();
            FloorClipWidth = reader.ReadInt32();
            FloorClipHeight = reader.ReadInt32();
            OffsetX = reader.ReadInt32();
            OffsetY = reader.ReadInt32();
            TargetSize = reader.ReadInt32();
        }

        #endregion
    }
}
