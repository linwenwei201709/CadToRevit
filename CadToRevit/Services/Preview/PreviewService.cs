using System.Collections.Generic;
using Autodesk.Revit.DB;
using CadToRevit.Models.Cad;

namespace CadToRevit.Services.Preview
{
    public static class PreviewService
    {
        private static readonly List<ElementId> PreviewElementIds = new List<ElementId>();

        public static void ShowLayerSegments(Document doc, View view, CadDataset dataset, ISet<string> selectedRawLayers)
        {
            if (doc == null || view == null || dataset == null || selectedRawLayers == null)
            {
                return;
            }

            Clear(doc);
            using (Transaction tx = new Transaction(doc, "CadToRevit Preview"))
            {
                tx.Start();
                foreach (CadSegment segment in dataset.Segments)
                {
                    if (segment == null || segment.P0 == null || segment.P1 == null)
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(segment.RawLayerName) || !selectedRawLayers.Contains(segment.RawLayerName))
                    {
                        continue;
                    }

                    Line line = Line.CreateBound(segment.P0, segment.P1);
                    DetailCurve detail = doc.Create.NewDetailCurve(view, line) as DetailCurve;
                    if (detail != null)
                    {
                        PreviewElementIds.Add(detail.Id);
                    }
                }

                tx.Commit();
            }
        }

        public static void Clear(Document doc)
        {
            if (doc == null || PreviewElementIds.Count == 0)
            {
                return;
            }

            using (Transaction tx = new Transaction(doc, "Clear CadToRevit Preview"))
            {
                tx.Start();
                foreach (ElementId id in new List<ElementId>(PreviewElementIds))
                {
                    try
                    {
                        doc.Delete(id);
                    }
                    catch
                    {
                    }
                }

                tx.Commit();
            }

            PreviewElementIds.Clear();
        }
    }
}
