using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using GpxSkiTracker.Analysis.Models;

/// <summary>Reads a track from the app archive XML or from a GPX file (Slopes export included). Segment breaks of a GPX are returned in segmentStarts.</summary>
public static class TrackLoader
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static List<TrackPoint> Load(string path, out List<int> segmentStarts)
    {
        segmentStarts = new List<int>();
        XDocument doc;
        try
        {
            doc = XDocument.Load(path);
        }
        catch (System.Xml.XmlException ex)
        {
            Console.Error.WriteLine(System.IO.Path.GetFileName(path) + ": damaged XML (" + ex.Message + "), reading it as text");
            return LoadGpxText(path, segmentStarts);
        }

        return doc.Root.Name.LocalName == "gpx" ? LoadGpx(doc, segmentStarts) : LoadArchive(doc);
    }

    /// <summary>Fallback for a damaged GPX: every well-formed trkpt block is taken, the broken ones are skipped.</summary>
    private static List<TrackPoint> LoadGpxText(string path, List<int> segmentStarts)
    {
        var list = new List<TrackPoint>();
        var text = System.IO.File.ReadAllText(path);
        var skipped = 0;
        foreach (var segText in text.Split(new[] { "<trkseg>" }, StringSplitOptions.None).Skip(1))
        {
            segmentStarts.Add(list.Count);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(segText, "<trkpt lat=\"([-0-9.]+)\" lon=\"([-0-9.]+)\">(.*?)</trkpt>", System.Text.RegularExpressions.RegexOptions.Singleline))
            {
                var body = m.Groups[3].Value;
                Func<string, string> field = n =>
                {
                    var f = System.Text.RegularExpressions.Regex.Match(body, "<(?:[a-z]+:)?" + n + ">([^<]*)<");
                    return f.Success ? f.Groups[1].Value : null;
                };
                var time = field("time");
                var ok = body.IndexOf("<trkpt", StringComparison.Ordinal) < 0 && time != null && field("vdop") != null && D(field("ele")).HasValue;
                if (!ok) { skipped++; continue; }
                list.Add(new TrackPoint
                {
                    Latitude = D(m.Groups[1].Value).Value,
                    Longitude = D(m.Groups[2].Value).Value,
                    Altitude = D(field("ele")),
                    AccuracyMeters = D(field("accuracy_horizontal")),
                    UtcTimestamp = Time(time),
                    SpeedMps = D(field("speed")),
                    CourseDeg = D(field("course"))
                });
            }
        }

        Console.Error.WriteLine("  skipped " + skipped + " damaged points");
        return list;
    }

    private static double? D(string s)
    {
        double v;
        return s != null && double.TryParse(s, NumberStyles.Float, Inv, out v) ? v : (double?)null;
    }

    private static DateTime Time(string s)
    {
        return DateTimeOffset.Parse(s, Inv).UtcDateTime;
    }

    /// <summary>As MainViewModel.TimeOf in the app: the time of the GPS fix when the sample has it (fixes handed over in a batch share one recording time).</summary>
    private static DateTime TimeOf(XElement s)
    {
        var recorded = Time((string)s.Element("UtcTimestamp"));
        var fix = (string)s.Element("FixTimestampUtc");
        if (string.IsNullOrEmpty(fix)) return recorded;
        var f = Time(fix);
        return f <= recorded.AddSeconds(2) && f.Year > 2000 ? f : recorded;
    }

    private static double? Magnitude(XElement s)
    {
        var x = D((string)s.Element("AccelerationX"));
        var y = D((string)s.Element("AccelerationY"));
        var z = D((string)s.Element("AccelerationZ"));
        if (!x.HasValue || !y.HasValue || !z.HasValue) return null;
        return Math.Sqrt(x.Value * x.Value + y.Value * y.Value + z.Value * z.Value);
    }

    private static List<TrackPoint> LoadArchive(XDocument doc)
    {
        var list = new List<TrackPoint>();
        foreach (var s in doc.Root.Element("Samples").Elements("GpsSample"))
        {
            list.Add(new TrackPoint
            {
                Latitude = D((string)s.Element("Latitude")).Value,
                Longitude = D((string)s.Element("Longitude")).Value,
                Altitude = D((string)s.Element("Altitude")),
                AccuracyMeters = D((string)s.Element("AccuracyMeters")),
                UtcTimestamp = TimeOf(s),
                SpeedMps = D((string)s.Element("SpeedMetersPerSecond")),
                CourseDeg = D((string)s.Element("CourseDegrees")),
                IsRepeat = (string)s.Element("IsRepeat") == "true",
                AccelG = Magnitude(s),
                VibrationG = D((string)s.Element("AccelVibrationG"))
            });
        }
        return list.OrderBy(p => p.UtcTimestamp).ToList();
    }

    private static List<TrackPoint> LoadGpx(XDocument doc, List<int> segmentStarts)
    {
        var list = new List<TrackPoint>();
        foreach (var seg in doc.Descendants().Where(e => e.Name.LocalName == "trkseg"))
        {
            segmentStarts.Add(list.Count);
            foreach (var p in seg.Elements().Where(e => e.Name.LocalName == "trkpt"))
            {
                var node = p;
                Func<string, string> field = n => node.Descendants().Where(e => e.Name.LocalName == n).Select(e => e.Value).FirstOrDefault();
                list.Add(new TrackPoint
                {
                    Latitude = D((string)p.Attribute("lat")).Value,
                    Longitude = D((string)p.Attribute("lon")).Value,
                    Altitude = D(field("ele")),
                    AccuracyMeters = D(field("accuracy_horizontal")),
                    UtcTimestamp = Time(field("time")),
                    SpeedMps = D(field("speed")),
                    CourseDeg = D(field("course"))
                });
            }
        }
        return list;
    }
}
