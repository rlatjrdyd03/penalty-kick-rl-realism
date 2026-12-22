using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace PenaltyKickRL.Evaluation
{
    public enum EpisodeOutcome { Goal, Save, Miss }
    public enum EpisodeRole { Shooter, Goalie }

    public sealed class EpisodeRecord
    {
        public string Checkpoint;
        public EpisodeRole Role;
        public string Opponent;
        public int Episode;
        public float? ShotY;
        public float? ShotZ;
        public float? DiveY;
        public float? DiveZ;
        // Seconds relative to actual ball launch (not kick lock): diveTime - launchTime.
        // Negative means the dive started before launch. Use the same clock for both.
        // Leave null if no dive, no launch, or the relative time was not measured.
        public float? DiveStartTime;
        public float? KeeperZAtKick;
        public bool? KeeperTouched;
        public float? ActualShotY;
        public float? ActualShotZ;
        public float? HitY;
        public float? HitZ;
        public bool? GroundTouched;
        public bool? FrameTouched;
        public EpisodeOutcome Result;
    }

    /// <summary>One writer per file. Caller supplies one record per completed episode.</summary>
    public sealed class EpisodeCsvWriter : IDisposable
    {
        public const string Header = "checkpoint,role,opponent,episode,shot_y,shot_z,dive_y,dive_z,dive_start_time,result,keeper_z_at_kick,hit_y,hit_z,ground_touched,frame_touched,keeper_touched,actual_shot_y,actual_shot_z";
        readonly StreamWriter writer;
        public string FilePath { get; }
        bool disposed;

        public EpisodeCsvWriter(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("CSV path is required.", nameof(path));
            FilePath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var stream = new FileStream(FilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            try
            {
                bool empty = stream.Length == 0;
                if (!empty)
                {
                    using (var reader = new StreamReader(stream, Encoding.UTF8, true, 1024, true))
                        if (reader.ReadLine() != Header)
                            throw new InvalidDataException("Existing CSV has a different header. Choose a new file.");
                    stream.Seek(-1, SeekOrigin.End);
                    int last = stream.ReadByte();
                    if (last != '\n' && last != '\r')
                        throw new InvalidDataException("Existing CSV ends with an incomplete line. Preserve it and choose a new file.");
                }
                stream.Seek(0, SeekOrigin.End);
                // BOM allows Korean text to open correctly in common desktop spreadsheet readers.
                writer = new StreamWriter(stream, new UTF8Encoding(true)) { NewLine = "\r\n", AutoFlush = true };
                if (empty) writer.WriteLine(Header);
            }
            catch { stream.Dispose(); throw; }
        }

        public void Write(EpisodeRecord row)
        {
            if (disposed) throw new ObjectDisposedException(nameof(EpisodeCsvWriter));
            Validate(row);
            writer.WriteLine(string.Join(",", new[] {
                Escape(row.Checkpoint), row.Role.ToString(), Escape(row.Opponent),
                row.Episode.ToString(CultureInfo.InvariantCulture),
                Number(row.ShotY), Number(row.ShotZ), Number(row.DiveY), Number(row.DiveZ),
                Number(row.DiveStartTime), row.Result.ToString(), Number(row.KeeperZAtKick),
                Number(row.HitY), Number(row.HitZ),
                row.GroundTouched.HasValue ? (row.GroundTouched.Value ? "1" : "0") : "",
                row.FrameTouched.HasValue ? (row.FrameTouched.Value ? "1" : "0") : "",
                row.KeeperTouched.HasValue ? (row.KeeperTouched.Value ? "1" : "0") : "",
                Number(row.ActualShotY), Number(row.ActualShotZ)
            }));
        }

        static void Validate(EpisodeRecord row)
        {
            if (row == null) throw new ArgumentNullException(nameof(row));
            if (string.IsNullOrWhiteSpace(row.Checkpoint) || string.IsNullOrWhiteSpace(row.Opponent))
                throw new ArgumentException("Checkpoint and opponent are required.");
            if (row.Episode < 1 || !Enum.IsDefined(typeof(EpisodeRole), row.Role) || !Enum.IsDefined(typeof(EpisodeOutcome), row.Result))
                throw new ArgumentException("Episode must be positive; role and result must be valid enums.");
            if (row.ShotY.HasValue != row.ShotZ.HasValue || row.DiveY.HasValue != row.DiveZ.HasValue)
                throw new ArgumentException("Supply both coordinates of a shot/dive, or leave both empty.");
            if (row.ActualShotY.HasValue != row.ActualShotZ.HasValue || row.HitY.HasValue != row.HitZ.HasValue)
                throw new ArgumentException("Supply both crossing coordinates, or neither.");
            if (row.DiveStartTime.HasValue && !row.DiveY.HasValue)
                throw new ArgumentException("A dive time requires dive coordinates.");
            foreach (var value in new[] { row.ShotY, row.ShotZ, row.DiveY, row.DiveZ, row.DiveStartTime, row.KeeperZAtKick, row.HitY, row.HitZ, row.ActualShotY, row.ActualShotZ })
                if (value.HasValue && (float.IsNaN(value.Value) || float.IsInfinity(value.Value)))
                    throw new ArgumentException("CSV measurements must be finite, or null when unknown.");
        }

        static string Number(float? value) => value.HasValue ? value.Value.ToString("R", CultureInfo.InvariantCulture) : "";
        static string Escape(string value)
        {
            return value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0
                ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            writer.Dispose();
        }
    }
}
