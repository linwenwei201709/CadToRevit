using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace CadToRevit.Services.Columns
{
    public static class ColumnPlacementService
    {
        public static List<FamilyInstance> PlaceColumns(
            Document doc,
            IEnumerable<ColumnCandidate> candidates,
            FamilySymbol symbol,
            Level level)
        {
            List<FamilyInstance> result = new List<FamilyInstance>();
            if (doc == null || symbol == null || level == null)
            {
                return result;
            }

            if (!symbol.IsActive)
            {
                symbol.Activate();
                doc.Regenerate();
            }

            foreach (ColumnCandidate candidate in candidates ?? new List<ColumnCandidate>())
            {
                if (candidate == null || candidate.Center == null)
                {
                    continue;
                }

                FamilyInstance instance = doc.Create.NewFamilyInstance(
                    candidate.Center,
                    symbol,
                    level,
                    StructuralType.Column);
                if (instance != null)
                {
                    result.Add(instance);
                }
            }

            return result;
        }
    }
}
