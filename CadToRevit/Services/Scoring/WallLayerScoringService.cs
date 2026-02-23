using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CadToRevit.Models.Cad;
using CadToRevit.Models.Scoring;

namespace CadToRevit.Services.Scoring
{
    public static class WallLayerScoringService
    {
        public static List<WallLayerCandidate> Score(CadDataset dataset)
        {
            List<WallLayerCandidate> result = new List<WallLayerCandidate>();
            if (dataset == null || dataset.SegmentsByRawLayer == null)
            {
                return result;
            }

            foreach (KeyValuePair<string, List<CadSegment>> kv in dataset.SegmentsByRawLayer)
            {
                List<CadSegment> segments = kv.Value
                    .Where(IsValidLine)
                    .ToList();
                if (segments.Count == 0)
                {
                    continue;
                }

                WallLayerCandidate candidate = BuildCandidate(kv.Key, segments);
                result.Add(candidate);
            }

            return result.OrderByDescending(x => x.Score).ToList();
        }

        private static WallLayerCandidate BuildCandidate(string rawLayerName, List<CadSegment> segments)
        {
            int segmentCount = segments.Count;
            int pairCount = 0;
            List<double> distancesFeet = new List<double>();
            double cosTol = Math.Cos(2.0 * Math.PI / 180.0);

            for (int i = 0; i < segments.Count; i++)
            {
                for (int j = i + 1; j < segments.Count; j++)
                {
                    CadSegment a = segments[i];
                    CadSegment b = segments[j];
                    XYZ da = Normalize2D(a.P1 - a.P0);
                    XYZ db = Normalize2D(b.P1 - b.P0);
                    if (Math.Abs(Dot2D(da, db)) < cosTol)
                    {
                        continue;
                    }

                    double dist = Math.Abs(SignedDistanceFeet(a.P0, b.P0, da));
                    if (dist < 0.25 || dist > 1.5)
                    {
                        continue;
                    }

                    pairCount++;
                    distancesFeet.Add(dist);
                }
            }

            double peakFeet;
            double peakStrength;
            ComputePeak(distancesFeet, out peakFeet, out peakStrength);

            int longCount = segments.Count(x => x.P0.DistanceTo(x.P1) > 2.0);
            double longRatio = segmentCount == 0 ? 0 : (double)longCount / segmentCount;
            double connectivityScore = ComputeConnectivityScore(segments);
            double hintScore = ComputeNameHintScore(rawLayerName);
            double pairDensity = segmentCount == 0 ? 0 : (double)pairCount / segmentCount;
            double pairDensityNorm = Clamp01(pairDensity / 0.15);

            double score = (35.0 * pairDensityNorm) +
                           (30.0 * peakStrength) +
                           (15.0 * connectivityScore) +
                           (15.0 * longRatio) +
                           (5.0 * hintScore);

            return new WallLayerCandidate
            {
                RawLayerName = rawLayerName,
                Score = Math.Round(score, 2),
                SegmentCount = segmentCount,
                ParallelPairCount = pairCount,
                ThicknessPeakFeet = peakFeet,
                PeakStrength = peakStrength,
                LongSegRatio = longRatio,
                ConnectivityScore = connectivityScore,
                NameHintScore = hintScore,
                Notes = "MVP score"
            };
        }

        private static bool IsValidLine(CadSegment s)
        {
            return s != null && s.P0 != null && s.P1 != null && s.P0.DistanceTo(s.P1) > 1e-6;
        }

        private static void ComputePeak(List<double> distancesFeet, out double peakFeet, out double peakStrength)
        {
            peakFeet = 0;
            peakStrength = 0;
            if (distancesFeet == null || distancesFeet.Count == 0)
            {
                return;
            }

            Dictionary<int, int> bins = new Dictionary<int, int>();
            foreach (double d in distancesFeet)
            {
                int bin = (int)Math.Round(d / 0.02);
                if (!bins.ContainsKey(bin))
                {
                    bins[bin] = 0;
                }

                bins[bin]++;
            }

            KeyValuePair<int, int> peak = bins.OrderByDescending(x => x.Value).First();
            peakFeet = peak.Key * 0.02;
            peakStrength = (double)peak.Value / distancesFeet.Count;
        }

        private static double ComputeConnectivityScore(List<CadSegment> segments)
        {
            if (segments == null || segments.Count == 0)
            {
                return 0;
            }

            double tol = 0.03;
            int connected = 0;
            for (int i = 0; i < segments.Count; i++)
            {
                bool hasTouch = false;
                for (int j = 0; j < segments.Count; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }

                    if (Touch(segments[i], segments[j], tol))
                    {
                        hasTouch = true;
                        break;
                    }
                }

                if (hasTouch)
                {
                    connected++;
                }
            }

            return (double)connected / segments.Count;
        }

        private static bool Touch(CadSegment a, CadSegment b, double tol)
        {
            XYZ[] pa = { a.P0, a.P1 };
            XYZ[] pb = { b.P0, b.P1 };
            foreach (XYZ p in pa)
            {
                foreach (XYZ q in pb)
                {
                    if (p.DistanceTo(q) <= tol)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static double ComputeNameHintScore(string rawLayerName)
        {
            if (string.IsNullOrWhiteSpace(rawLayerName))
            {
                return 0;
            }

            string s = rawLayerName.ToUpperInvariant();
            string[] hints = { "WALL", "A-WALL", "PART", "FURR", "STRUCTURE" };
            foreach (string hint in hints)
            {
                if (s.Contains(hint))
                {
                    return 1.0;
                }
            }

            return 0.0;
        }

        private static XYZ Normalize2D(XYZ v)
        {
            double len = Math.Sqrt((v.X * v.X) + (v.Y * v.Y));
            if (len < 1e-9)
            {
                return new XYZ(1, 0, 0);
            }

            return new XYZ(v.X / len, v.Y / len, 0);
        }

        private static double SignedDistanceFeet(XYZ pA, XYZ pB, XYZ dir)
        {
            XYZ n = new XYZ(-dir.Y, dir.X, 0);
            return Dot2D(pB - pA, n);
        }

        private static double Dot2D(XYZ a, XYZ b)
        {
            return (a.X * b.X) + (a.Y * b.Y);
        }

        private static double Clamp01(double v)
        {
            if (v < 0)
            {
                return 0;
            }

            if (v > 1)
            {
                return 1;
            }

            return v;
        }
    }
}
