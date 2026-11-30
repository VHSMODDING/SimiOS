using FSO.Content.Framework;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using System.Linq;

namespace FSO.Content.TS1
{
    public class TS1JobProvider
    {
        public IffFile JobResource;
        public int NumJobs;
        
        public TS1JobProvider(TS1Provider provider)
        {
            JobResource = (IffFile)provider.Get("work.iff");
            //"The Sims: Seasons" (fan expansion) adds careers 22..26 (SeasonsCareers.iff, in Content/TS1Extra/seasons_content.far)
            try
            {
                if ((provider.Get("SeasonsCareers.iff") ?? provider.Get("seasonscareers.iff")) is IffFile extra)
                {
                    foreach (var carr in extra.List<CARR>() ?? new System.Collections.Generic.List<CARR>())
                        if (JobResource.Get<CARR>(carr.ChunkID) == null && carr.Name != null) JobResource.AddChunk(carr); //(Name: read the chunk while its file is its parent)
                    foreach (var str in extra.List<STR>() ?? new System.Collections.Generic.List<STR>())
                        if (JobResource.Get<STR>(str.ChunkID) == null && str.Length >= 0) JobResource.AddChunk(str);
                }
            }
            catch (System.Exception e) { System.Console.WriteLine("Seasons careers not loaded: " + e); }
            NumJobs = JobResource.List<CARR>().Count-1; //loads all jobs
        }

        public short GetJobData(ushort jobID, int jobLevel, int data)
        {
            return (short)(JobResource.Get<CARR>(jobID)?.GetJobData(jobLevel, data) ?? 0);
        }

        public CARR GetJob(ushort jobID)
        {
            return JobResource.Get<CARR>(jobID);
        }

        public short SetToNext(short current)
        {
            //in id order, without work.iff's placeholder 65535 (read as -1, it ended the list after career 10)
            return (short)(JobResource.List<CARR>().Where(x => x.ChunkID > current && x.ChunkID < 0x8000).OrderBy(x => x.ChunkID).FirstOrDefault()?.ChunkID ?? -1);
        }

        public string JobOffer(short jobID, int jobLevel)
        {
            //TODO: use STR#
            var job = JobResource.Get<CARR>((ushort)jobID);
            return (job?.Name ?? "(unknown)") + " career track for a " + job?.JobLevels[jobLevel].JobName + ".";
        }

        public STR JobStrings(short jobID)
        {
            //TODO: use STR#
            return JobResource.Get<STR>((ushort)jobID);
        }

        public JobLevel GetJobLevel(short jobID, int jobLevel)
        {
            var job = JobResource.Get<CARR>((ushort)jobID);
            return job?.JobLevels[jobLevel];
        }
    }
}
