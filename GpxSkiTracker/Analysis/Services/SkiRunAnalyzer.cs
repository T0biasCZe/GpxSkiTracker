using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Analysis.ResortMetadata.Models;

namespace GpxSkiTracker.Analysis.Services
{
    public class SkiRunAnalyzer
    {
        public void DetectSlopesAndLifts(
            IList<TrackPoint> track,
            ResortDefinition resort,
            out List<SlopeDefinition> detectedSlopes,
            out List<LiftDefinition> detectedLifts)
        {
            detectedSlopes = new List<SlopeDefinition>();
            detectedLifts = new List<LiftDefinition>();
            if (resort == null || track == null || track.Count < 2)
            {
                return;
            }

            var trackList = track.ToList();
            foreach (var slope in resort.Slopes)
            {
                if (slope.Polygon == null || slope.Polygon.Count < 3)
                {
                    continue;
                }

                var minDistance = slope.MinDistanceInside > 0 ? slope.MinDistanceInside : 120.0;
                var distanceInside = GeoDetectionHelpers.DistanceInsidePolygon(trackList, slope.Polygon);
                if (distanceInside >= minDistance)
                {
                    detectedSlopes.Add(slope);
                }
            }

            foreach (var lift in resort.Lifts)
            {
                var line = lift.Polyline;
                if (line == null || line.Count < 2)
                {
                    if (lift.StartStation != null && lift.StartStation.Point != null && lift.EndStation != null && lift.EndStation.Point != null)
                    {
                        line = new List<GeoPoint> { lift.StartStation.Point, lift.EndStation.Point };
                    }
                }

                if (line == null || line.Count < 2)
                {
                    continue;
                }

                var fraction = GeoDetectionHelpers.FractionOfPolylineCovered(trackList, line, 15.0);
                if (fraction >= 0.70)
                {
                    detectedLifts.Add(lift);
                }
            }
        }

        public SkiRunAnalysisResult Analyze(IList<TrackPoint> inputPoints, string sourceFileName, AnalysisOptions options, Action<SkiRunAnalysisProgress> progressCallback)
        {
            if (options == null)
            {
                options = AnalysisOptions.CreateDefault();
            }

            var sanitized = Normalize(inputPoints, options);
            var result = new SkiRunAnalysisResult
            {
                SourceFileName = sourceFileName,
                OriginalPointCount = inputPoints == null ? 0 : inputPoints.Count,
                AnalyzedPointCount = sanitized.Count
            };

            if (sanitized.Count == 0)
            {
                progressCallback?.Invoke(new SkiRunAnalysisProgress
                {
                    ProcessedPoints = 0,
                    TotalPoints = 0,
                    StatusText = "Žádná data k analýze."
                });
                return result;
            }

            result.StartUtc = sanitized[0].UtcTimestamp;
            result.EndUtc = sanitized[sanitized.Count - 1].UtcTimestamp;
            result.TotalDuration = result.EndUtc - result.StartUtc;
            result.TotalDistanceMeters = 0;

            var smoothedAltitudes = BuildSmoothedAltitudes(sanitized, Math.Max(1, options.SmoothingWindowSize));
            var pointTypes = new List<SkiSectionType>(sanitized.Count - 1);

            for (var index = 1; index < sanitized.Count; index++)
            {
                var previous = sanitized[index - 1];
                var current = sanitized[index];
                var deltaSeconds = (current.UtcTimestamp - previous.UtcTimestamp).TotalSeconds;
                if (deltaSeconds <= 0)
                {
                    deltaSeconds = 1.0;
                }

                var distanceMeters = DistanceMeters(previous.Latitude, previous.Longitude, current.Latitude, current.Longitude);
                var speedMetersPerSecond = distanceMeters / deltaSeconds;
                result.TotalDistanceMeters += distanceMeters;

                var deltaAltitude = GetAltitude(current, smoothedAltitudes[index]) - GetAltitude(previous, smoothedAltitudes[index - 1]);
                var verticalSpeed = deltaAltitude / deltaSeconds;

                var trend = BuildTrendWindow(sanitized, smoothedAltitudes, index, options);
                var trendVerticalSpeed = trend.WindowSeconds > 0 ? trend.AltitudeDeltaMeters / trend.WindowSeconds : verticalSpeed;
                var trendHorizontalSpeed = trend.WindowSeconds > 0 ? trend.DistanceMeters / trend.WindowSeconds : speedMetersPerSecond;
                var slope = trend.DistanceMeters > 0.1 ? trend.AltitudeDeltaMeters / trend.DistanceMeters : 0;

                var accuracy = AverageAccuracy(previous.AccuracyMeters, current.AccuracyMeters);
                var sectionType = ClassifySegment(
                    speedMetersPerSecond,
                    trendHorizontalSpeed,
                    trendVerticalSpeed,
                    trend.AltitudeDeltaMeters,
                    slope,
                    distanceMeters,
                    trend.DistanceMeters,
                    accuracy,
                    options,
                    trend.WindowSeconds);
                pointTypes.Add(sectionType);

                if (progressCallback != null && (index % 10 == 0 || index == sanitized.Count - 1))
                {
                    progressCallback(new SkiRunAnalysisProgress
                    {
                        ProcessedPoints = index + 1,
                        TotalPoints = sanitized.Count,
                        StatusText = string.Format(CultureInfo.InvariantCulture, "Analyzuji bod {0}/{1}", index + 1, sanitized.Count)
                    });
                }
            }

            pointTypes = SmoothPointTypes(pointTypes, 2);

            var sections = BuildSections(sanitized, pointTypes, options);
            MergeShortSections(sections, options.MinSectionDuration);
            NormalizeStationAreaSections(sections, options);
            MergeAdjacentSameType(sections);
            PopulateResult(result, sections);

            progressCallback?.Invoke(new SkiRunAnalysisProgress
            {
                ProcessedPoints = sanitized.Count,
                TotalPoints = sanitized.Count,
                StatusText = string.Format(CultureInfo.InvariantCulture, "Hotovo. Nalezeno {0} sekcí.", result.Sections.Count)
            });

            return result;
        }

        private static List<TrackPoint> Normalize(IList<TrackPoint> inputPoints, AnalysisOptions options)
        {
            var list = inputPoints == null ? new List<TrackPoint>() : inputPoints.Where(point => point != null).ToList();

            if (list.Count == 0)
            {
                return list;
            }

            var startIndex = Math.Max(0, options.TrimStartPoints);
            var endIndex = Math.Max(0, options.TrimEndPoints);
            var count = list.Count - startIndex - endIndex;
            if (count <= 0)
            {
                return new List<TrackPoint>();
            }

            var trimmed = list.Skip(startIndex).Take(count).ToList();
            return trimmed;
        }

        private static List<double> BuildSmoothedAltitudes(IList<TrackPoint> points, int windowSize)
        {
            var altitudes = new List<double>(points.Count);
            for (var index = 0; index < points.Count; index++)
            {
                var startIndex = Math.Max(0, index - windowSize + 1);
                var values = new List<double>();

                for (var sampleIndex = startIndex; sampleIndex <= index; sampleIndex++)
                {
                    if (points[sampleIndex].Altitude.HasValue)
                    {
                        values.Add(points[sampleIndex].Altitude.Value);
                    }
                }

                if (values.Count == 0)
                {
                    altitudes.Add(index > 0 ? altitudes[index - 1] : 0);
                }
                else
                {
                    altitudes.Add(values.Average());
                }
            }

            return altitudes;
        }

        private static double GetAltitude(TrackPoint point, double fallbackAltitude)
        {
            return point.Altitude.HasValue ? point.Altitude.Value : fallbackAltitude;
        }

        private static double AverageAccuracy(double? first, double? second)
        {
            if (first.HasValue && second.HasValue)
            {
                return (first.Value + second.Value) / 2.0;
            }

            if (first.HasValue)
            {
                return first.Value;
            }

            if (second.HasValue)
            {
                return second.Value;
            }

            return double.PositiveInfinity;
        }

        private static SkiSectionType ClassifySegment(
            double localSpeedMetersPerSecond,
            double trendSpeedMetersPerSecond,
            double trendVerticalSpeed,
            double trendAltitudeDeltaMeters,
            double slope,
            double localDistanceMeters,
            double trendDistanceMeters,
            double accuracyMeters,
            AnalysisOptions options,
            double trendWindowSeconds)
        {
            var absoluteVerticalSpeed = Math.Abs(trendVerticalSpeed);
            var effectiveSpeed = Math.Max(localSpeedMetersPerSecond, trendSpeedMetersPerSecond);
            var hasReliableTrendWindow = trendWindowSeconds >= options.TrendMinWindowSeconds;
            var hasStrongAltitudeTrend = Math.Abs(trendAltitudeDeltaMeters) >= options.TrendSwitchAltitudeThresholdMeters;

            if (effectiveSpeed <= options.WaitingSpeedMetersPerSecond)
            {
                if (accuracyMeters <= options.WaitingAccuracyMeters || double.IsPositiveInfinity(accuracyMeters))
                {
                    return SkiSectionType.Waiting;
                }

                if (localDistanceMeters < options.MinDistanceForMovementMeters)
                {
                    return SkiSectionType.Waiting;
                }
            }

            if (hasReliableTrendWindow && hasStrongAltitudeTrend && trendAltitudeDeltaMeters > 0 && trendVerticalSpeed >= options.MinAbsoluteVerticalSpeedMetersPerSecond && slope > 0.01)
            {
                if (effectiveSpeed >= options.MinSpeedUphillMetersPerSecond || trendDistanceMeters >= options.MinDistanceForMovementMeters)
                {
                    return SkiSectionType.Uphill;
                }
            }

            if (hasReliableTrendWindow && hasStrongAltitudeTrend && trendAltitudeDeltaMeters < 0 && trendVerticalSpeed <= -options.MinAbsoluteVerticalSpeedMetersPerSecond && effectiveSpeed >= options.MinSpeedDownhillMetersPerSecond)
            {
                return SkiSectionType.Downhill;
            }

            if (absoluteVerticalSpeed < options.MinAbsoluteVerticalSpeedMetersPerSecond)
            {
                if (effectiveSpeed >= options.WaitingSpeedMetersPerSecond)
                {
                    return SkiSectionType.Transfer;
                }

                return SkiSectionType.Waiting;
            }

            if (trendVerticalSpeed > 0 && hasStrongAltitudeTrend)
            {
                return SkiSectionType.Uphill;
            }

            if (trendVerticalSpeed < 0 && hasStrongAltitudeTrend)
            {
                return SkiSectionType.Downhill;
            }

            return SkiSectionType.Transfer;
        }

        private static List<SkiSection> BuildSections(IList<TrackPoint> points, IList<SkiSectionType> pointTypes, AnalysisOptions options)
        {
            var sections = new List<SkiSection>();
            if (points.Count < 2 || pointTypes.Count == 0)
            {
                return sections;
            }

            var currentType = pointTypes[0];
            var currentStartIndex = 0;

            for (var index = 1; index < pointTypes.Count; index++)
            {
                var type = pointTypes[index];
                if (type == currentType)
                {
                    continue;
                }

                sections.Add(CreateSection(points, currentStartIndex, index, currentType));
                currentType = type;
                currentStartIndex = index;
            }

            sections.Add(CreateSection(points, currentStartIndex, pointTypes.Count, currentType));
            return sections;
        }

        private static SkiSection CreateSection(IList<TrackPoint> points, int startSegmentIndex, int endSegmentIndexExclusive, SkiSectionType type)
        {
            var startPointIndex = Math.Max(0, startSegmentIndex);
            var endPointIndex = Math.Min(points.Count - 1, endSegmentIndexExclusive);
            if (endPointIndex < startPointIndex)
            {
                endPointIndex = startPointIndex;
            }

            var startPoint = points[startPointIndex];
            var endPoint = points[endPointIndex];
            var section = new SkiSection
            {
                Type = type,
                StartUtc = startPoint.UtcTimestamp,
                EndUtc = endPoint.UtcTimestamp,
                PointCount = Math.Max(1, endPointIndex - startPointIndex + 1),
                StartPointIndex = startPointIndex,
                EndPointIndex = endPointIndex
            };

            var distanceMeters = 0.0;
            var altitudeStart = GetAltitude(points[startPointIndex], points[startPointIndex].Altitude ?? 0);
            var altitudeEnd = altitudeStart;
            for (var index = startPointIndex + 1; index <= endPointIndex && index < points.Count; index++)
            {
                distanceMeters += DistanceMeters(points[index - 1].Latitude, points[index - 1].Longitude, points[index].Latitude, points[index].Longitude);
                altitudeEnd = GetAltitude(points[index], altitudeEnd);
            }

            section.DistanceMeters = distanceMeters;
            section.AltitudeChangeMeters = altitudeEnd - altitudeStart;

            var durationSeconds = (section.EndUtc - section.StartUtc).TotalSeconds;
            if (durationSeconds > 0)
            {
                section.AverageSpeedMetersPerSecond = distanceMeters / durationSeconds;
            }

            return section;
        }

        private static void MergeShortSections(List<SkiSection> sections, TimeSpan minDuration)
        {
            if (sections.Count < 2)
            {
                return;
            }

            var index = 0;
            while (index < sections.Count)
            {
                var section = sections[index];
                if ((section.EndUtc - section.StartUtc) >= minDuration)
                {
                    index++;
                    continue;
                }

                if (index > 0)
                {
                    MergeIntoPrevious(sections, index);
                    continue;
                }

                if (sections.Count > 1)
                {
                    MergeIntoNext(sections, index);
                    continue;
                }

                break;
            }
        }

        private static void MergeIntoPrevious(List<SkiSection> sections, int index)
        {
            var previous = sections[index - 1];
            var current = sections[index];

            previous.EndUtc = current.EndUtc;
            previous.EndPointIndex = Math.Max(previous.EndPointIndex, current.EndPointIndex);
            previous.PointCount += current.PointCount;
            previous.DistanceMeters += current.DistanceMeters;
            previous.AltitudeChangeMeters = current.AltitudeChangeMeters + previous.AltitudeChangeMeters;

            var durationSeconds = (previous.EndUtc - previous.StartUtc).TotalSeconds;
            previous.AverageSpeedMetersPerSecond = durationSeconds > 0 ? previous.DistanceMeters / durationSeconds : 0;
            sections.RemoveAt(index);
        }

        private static void MergeIntoNext(List<SkiSection> sections, int index)
        {
            if (index < 0 || index >= sections.Count - 1)
            {
                return;
            }

            var current = sections[index];
            var next = sections[index + 1];

            next.StartUtc = current.StartUtc;
            next.StartPointIndex = Math.Min(next.StartPointIndex, current.StartPointIndex);
            next.PointCount += current.PointCount;
            next.DistanceMeters += current.DistanceMeters;
            next.AltitudeChangeMeters += current.AltitudeChangeMeters;

            var durationSeconds = (next.EndUtc - next.StartUtc).TotalSeconds;
            next.AverageSpeedMetersPerSecond = durationSeconds > 0 ? next.DistanceMeters / durationSeconds : 0;
            sections.RemoveAt(index);
        }

        private static void NormalizeStationAreaSections(List<SkiSection> sections, AnalysisOptions options)
        {
            if (sections == null || sections.Count == 0)
            {
                return;
            }

            // 1) Reclassify obvious non-moving false positives (e.g. "Downhill" with ~0 m distance) as Waiting.
            var tinyMovementDistance = Math.Max(1.0, options.MinDistanceForMovementMeters);
            for (var i = 0; i < sections.Count; i++)
            {
                var section = sections[i];
                var durationSeconds = Math.Max(0, (section.EndUtc - section.StartUtc).TotalSeconds);
                var almostNoMovement = section.DistanceMeters <= tinyMovementDistance;
                var almostNoAltitudeChange = Math.Abs(section.AltitudeChangeMeters) <= 3.0;

                if ((section.Type == SkiSectionType.Downhill || section.Type == SkiSectionType.Uphill) &&
                    almostNoMovement &&
                    almostNoAltitudeChange &&
                    durationSeconds <= 90)
                {
                    section.Type = SkiSectionType.Waiting;
                }
            }

            // 2) Before an Uphill section, collapse station-area artifacts:
            //    Transfer + Waiting + Transfer, or Waiting + tiny Downhill + short Transfer, etc. => one Waiting block.
            for (var uphillIndex = 0; uphillIndex < sections.Count; uphillIndex++)
            {
                if (sections[uphillIndex].Type != SkiSectionType.Uphill)
                {
                    continue;
                }

                var start = uphillIndex - 1;
                while (start >= 0)
                {
                    var candidate = sections[start];
                    if (candidate.Type == SkiSectionType.Waiting || candidate.Type == SkiSectionType.Transfer)
                    {
                        start--;
                        continue;
                    }

                    if (candidate.Type == SkiSectionType.Downhill && IsTinyStationArtifact(candidate, options))
                    {
                        start--;
                        continue;
                    }

                    break;
                }

                var blockStart = start + 1;
                var blockEnd = uphillIndex - 1;
                if (blockStart > blockEnd)
                {
                    continue;
                }

                var blockDuration = TimeSpan.Zero;
                var blockDistance = 0.0;
                var hasWaiting = false;
                var hasTransfer = false;
                var onlyStationLikeTypes = true;

                for (var index = blockStart; index <= blockEnd; index++)
                {
                    var part = sections[index];
                    var partDuration = part.EndUtc - part.StartUtc;
                    if (partDuration > TimeSpan.Zero)
                    {
                        blockDuration += partDuration;
                    }

                    blockDistance += Math.Max(0, part.DistanceMeters);
                    hasWaiting |= part.Type == SkiSectionType.Waiting;
                    hasTransfer |= part.Type == SkiSectionType.Transfer;

                    if (part.Type != SkiSectionType.Waiting &&
                        part.Type != SkiSectionType.Transfer &&
                        !(part.Type == SkiSectionType.Downhill && IsTinyStationArtifact(part, options)))
                    {
                        onlyStationLikeTypes = false;
                        break;
                    }
                }

                var stationLikeWindow = blockDuration <= TimeSpan.FromMinutes(4) && blockDistance <= 160.0;
                var followsDownhill = blockStart > 0 && sections[blockStart - 1].Type == SkiSectionType.Downhill;

                // Broader rule for bottom-station queues: after Downhill, Waiting+Transfer noise before Uphill
                // should be treated as one Waiting block even if it lasts a bit longer.
                var queueBeforeLiftWindow =
                    followsDownhill &&
                    hasWaiting &&
                    blockDuration <= TimeSpan.FromMinutes(10) &&
                    blockDistance <= 220.0;

                if (onlyStationLikeTypes && (stationLikeWindow || queueBeforeLiftWindow) && (hasWaiting || hasTransfer))
                {
                    for (var index = blockStart; index <= blockEnd; index++)
                    {
                        sections[index].Type = SkiSectionType.Waiting;
                    }
                }
            }
        }

        private static bool IsTinyStationArtifact(SkiSection section, AnalysisOptions options)
        {
            var durationSeconds = Math.Max(0, (section.EndUtc - section.StartUtc).TotalSeconds);
            var maxDistance = Math.Max(8.0, options.MinDistanceForMovementMeters * 2.0);
            var maxAltitudeDelta = Math.Max(6.0, options.TrendSwitchAltitudeThresholdMeters * 0.2);

            return durationSeconds <= 90 &&
                   section.DistanceMeters <= maxDistance &&
                   Math.Abs(section.AltitudeChangeMeters) <= maxAltitudeDelta;
        }

        private static void MergeAdjacentSameType(List<SkiSection> sections)
        {
            if (sections == null || sections.Count < 2)
            {
                return;
            }

            var index = 1;
            while (index < sections.Count)
            {
                if (sections[index - 1].Type == sections[index].Type)
                {
                    MergeIntoPrevious(sections, index);
                    continue;
                }

                index++;
            }
        }

        private static void PopulateResult(SkiRunAnalysisResult result, IEnumerable<SkiSection> sections)
        {
            result.Sections.Clear();
            result.DownhillCount = 0;
            result.UphillCount = 0;
            result.WaitingCount = 0;
            result.TransferCount = 0;

            foreach (var section in sections)
            {
                result.Sections.Add(section);
                switch (section.Type)
                {
                    case SkiSectionType.Downhill:
                        result.DownhillCount++;
                        break;
                    case SkiSectionType.Uphill:
                        result.UphillCount++;
                        break;
                    case SkiSectionType.Waiting:
                        result.WaitingCount++;
                        break;
                    case SkiSectionType.Transfer:
                        result.TransferCount++;
                        break;
                }
            }
        }

        private static double DistanceMeters(double lat1, double lon1, double lat2, double lon2)
        {
            const double earthRadiusMeters = 6371000.0;
            var dLat = DegreesToRadians(lat2 - lat1);
            var dLon = DegreesToRadians(lon2 - lon1);
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2)) *
                    Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return earthRadiusMeters * c;
        }

        private static double DegreesToRadians(double degrees)
        {
            return degrees * Math.PI / 180.0;
        }

        private static TrendWindowMetrics BuildTrendWindow(IList<TrackPoint> points, IList<double> smoothedAltitudes, int centerIndex, AnalysisOptions options)
        {
            var centerTime = points[centerIndex].UtcTimestamp;
            var backTime = centerTime.AddSeconds(-Math.Max(1, options.TrendLookbackSeconds));
            var forwardTime = centerTime.AddSeconds(Math.Max(1, options.TrendLookaheadSeconds));

            var backIndex = centerIndex;
            while (backIndex > 0 && points[backIndex].UtcTimestamp > backTime)
            {
                backIndex--;
            }

            var forwardIndex = centerIndex;
            while (forwardIndex < points.Count - 1 && points[forwardIndex].UtcTimestamp < forwardTime)
            {
                forwardIndex++;
            }

            if (forwardIndex <= backIndex)
            {
                return new TrendWindowMetrics();
            }

            var altitudeDelta = smoothedAltitudes[forwardIndex] - smoothedAltitudes[backIndex];
            var windowSeconds = (points[forwardIndex].UtcTimestamp - points[backIndex].UtcTimestamp).TotalSeconds;

            var distance = 0.0;
            for (var index = backIndex + 1; index <= forwardIndex; index++)
            {
                distance += DistanceMeters(
                    points[index - 1].Latitude,
                    points[index - 1].Longitude,
                    points[index].Latitude,
                    points[index].Longitude);
            }

            return new TrendWindowMetrics
            {
                AltitudeDeltaMeters = altitudeDelta,
                DistanceMeters = distance,
                WindowSeconds = windowSeconds > 0 ? windowSeconds : 0
            };
        }

        private static List<SkiSectionType> SmoothPointTypes(IList<SkiSectionType> source, int radius)
        {
            if (source == null || source.Count == 0 || radius <= 0)
            {
                return source == null ? new List<SkiSectionType>() : source.ToList();
            }

            var output = new List<SkiSectionType>(source.Count);
            for (var index = 0; index < source.Count; index++)
            {
                var start = Math.Max(0, index - radius);
                var end = Math.Min(source.Count - 1, index + radius);

                var counts = new Dictionary<SkiSectionType, int>();
                for (var sampleIndex = start; sampleIndex <= end; sampleIndex++)
                {
                    var type = source[sampleIndex];
                    if (!counts.ContainsKey(type))
                    {
                        counts[type] = 0;
                    }

                    counts[type]++;
                }

                var best = source[index];
                var bestCount = -1;
                foreach (var pair in counts)
                {
                    if (pair.Value > bestCount)
                    {
                        best = pair.Key;
                        bestCount = pair.Value;
                    }
                }

                output.Add(best);
            }

            return output;
        }

        private class TrendWindowMetrics
        {
            public double AltitudeDeltaMeters { get; set; }

            public double DistanceMeters { get; set; }

            public double WindowSeconds { get; set; }
        }
    }
}
