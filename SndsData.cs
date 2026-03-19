using Elastic.Apm.Api;
using Elastic.Apm.Api.Kubernetes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace SsoTemplateFileGenerator
{
    public class GeneralSndsData
    {
        public string? Product { get; set; }
        public double FieldWidth { get; set; }
        public double FieldHeight { get; set; }
        public double GridShiftX { get; set; }
        public double GridShiftY { get; set; }
        public int NumFieldCols { get; set; }
        public int NumFieldRows { get; set; }

    
        public static GeneralSndsData GetGeneralSndsData(string fullPath)
        {
            XDocument sndsXDoc = XDocument.Load(fullPath) ?? throw new Exception("Failed to load the SNDs file.");
            return PullDataFromSnds(sndsXDoc);
        }

        /// <summary>
        /// Returns the grid-index coordinates (col, row) of all fields in the named shot map
        /// layer, or null if the layer is not found in the file.
        /// </summary>
        public static List<(int Col, int Row)>? GetShotMapCoordinates(string fullPath, string layerName)
        {
            XDocument sndsXDoc = XDocument.Load(fullPath) ?? throw new Exception("Failed to load the SNDs file.");
            XElement? layerEle = sndsXDoc.Descendants("Layer")
                .FirstOrDefault(l => string.Equals(
                    ((string?)l.Element("LayerName"))?.Trim(), layerName.Trim(),
                    StringComparison.OrdinalIgnoreCase));

            if (layerEle == null) return null;

            return layerEle.Elements("coordinates")
                .Select(c => (
                    Col: (int)HelperMethods.GetDouble(c, "x"),
                    Row: (int)HelperMethods.GetDouble(c, "y")))
                .ToList();
        }

        private static GeneralSndsData PullDataFromSnds(XDocument sndsXDoc)
        {
            GeneralSndsData sndsData = new();

            XElement rootEle = sndsXDoc.Root!;
            sndsData.Product = GetProjectName(sndsXDoc);
            XElement stepDistEle = HelperMethods.SelectRequiredNode(rootEle!, "AladdinReports/AladdinReport/Layer/SteppingDistanceUM/Field");
            string xAttribute = stepDistEle.Attribute("x")?.Value ??
                throw new Exception($"\"x\" attribute does not exist in node \"SteppingDistanceUM/Field\" in the file.");
            sndsData.FieldWidth = Math.Round(Convert.ToDouble(xAttribute) / 1000, 6);
            string yAttribute = stepDistEle.Attribute("y")?.Value ??
                throw new Exception($"\"y\" attribute does not exist in node \"SteppingDistanceUM/Field\" in the file.");
            sndsData.FieldHeight = Math.Round(Convert.ToDouble(yAttribute) / 1000, 6);

            XElement wfrToClusterCenterEle;
            XElement fullLayerEle = HelperMethods.SelectEitherRequiredNode(rootEle, "AladdinReports/AladdinReport/Layer[LayerName[contains(.,'METALS')]]", "AladdinReports/AladdinReport/Layer[LayerName[contains(.,'FULL')]]");
            wfrToClusterCenterEle = HelperMethods.SelectRequiredNode(fullLayerEle, "LayoutPosition/HalfScribeShiftedWaferCenterToClusterArrayCenter");

            string xOffsetAttribute = wfrToClusterCenterEle.Attribute("x")?.Value ??
                throw new Exception($"\"x\" attribute does not exist in node \"LayoutPosition/WaferCenterToTheClusterArrayCenter\" in the file.");
            var XOffset = Math.Round(Convert.ToDouble(xOffsetAttribute) / 1000, 6);
            string yOffsetAttribute = wfrToClusterCenterEle.Attribute("y")?.Value ??
                throw new Exception($"\"y\" attribute does not exist in node \"LayoutPosition/WaferCenterToTheClusterArrayCenter\" in the file.");
            var YOffset = Math.Round(Convert.ToDouble(yOffsetAttribute) / 1000, 6);

            var NumFieldCols = HelperMethods.GetInt(fullLayerEle, "FieldColumns");
            var NumFieldRows = HelperMethods.GetInt(fullLayerEle, "FieldRows");
            sndsData.NumFieldCols = NumFieldCols;
            sndsData.NumFieldRows = NumFieldRows;
            sndsData.GridShiftX = (NumFieldCols % 2 == 0) ? Math.Round(-(sndsData.FieldWidth / 2) + XOffset, 6) : Math.Round(XOffset, 6);
            sndsData.GridShiftY = (NumFieldRows % 2 == 0) ? Math.Round((sndsData.FieldHeight / 2) + YOffset, 6) : Math.Round(YOffset, 6);

            return sndsData;
        }

        private static string? GetProjectName(XDocument sndsXDoc)
        {
            XElement? projectNameNode = sndsXDoc.Descendants("GeneralInformation")
                .Elements("ProjectName")
                .FirstOrDefault()
                ?? sndsXDoc.Descendants("ProjectName").FirstOrDefault();

            if (projectNameNode == null) return null;

            string? fromAttribute = projectNameNode.Attribute("ProjectName")?.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(fromAttribute))
                return fromAttribute;

            string fromText = projectNameNode.Value?.Trim() ?? string.Empty;
            return string.IsNullOrWhiteSpace(fromText) ? null : fromText;
        }
    }

    public class IntelMarkSndsData
    {
        public string? MarkType { get; set; }
        public List<double>? IntrafieldX { get; set; }
        public List<double>? IntrafieldY { get; set; }

        public static List<IntelMarkSndsData> GetIntelMarkSndsData(string fullPath, string intelMarkX, string? intelMarkY = null)
            => MarkDataList(fullPath, intelMarkX, intelMarkY);

        private static List<IntelMarkSndsData> MarkDataList(string fullPath, string intelMarkX, string? intelMarkY)
        {
            List<IntelMarkSndsData> intelMarkSndsDataList = [];
            XDocument sndsXDoc = XDocument.Load(fullPath) ?? throw new Exception("Failed to load the SNDs file.");
            var rootEle = sndsXDoc.Root;
            var node = HelperMethods.SelectRequiredNodeList(rootEle!, "FABREPORTS/FABREPORT/ASML/ASML_BODY/ASML_CELL");

            // Process the X mark
            var dataX = ProcessCells(node, intelMarkX, "x");
            intelMarkSndsDataList.Add(dataX);

            // Process the Y mark if provided
            if (intelMarkY != null)
            {
                var dataY = ProcessCells(node, intelMarkY, "y");
                intelMarkSndsDataList.Add(dataY);
            }

            return intelMarkSndsDataList;
        }

        private static IntelMarkSndsData ProcessCells(IEnumerable<XElement> nodes, string intelMark, string orient)
        {
            string normalizedMark = (intelMark ?? string.Empty).Trim();
            string requestedOrient = (orient ?? string.Empty).Trim().ToLowerInvariant();
            string? alternateOrient = requestedOrient switch
            {
                "x" => "y",
                "y" => "x",
                _ => null
            };

            var allCells = nodes.ToList();
            List<XElement> matchingCells = FindMatchingCells(allCells, normalizedMark, requestedOrient, exactLabel: true);

            if (matchingCells.Count == 0 && alternateOrient != null)
                matchingCells = FindMatchingCells(allCells, normalizedMark, alternateOrient, exactLabel: true);

            if (matchingCells.Count == 0)
                matchingCells = FindMatchingCells(allCells, normalizedMark, requestedOrient, exactLabel: false);

            if (matchingCells.Count == 0 && alternateOrient != null)
                matchingCells = FindMatchingCells(allCells, normalizedMark, alternateOrient, exactLabel: false);

            IntelMarkSndsData data = new()
            {
                MarkType = intelMark,
                IntrafieldX = [],
                IntrafieldY = []
            };

            foreach (var cell in matchingCells)
            {
                data.IntrafieldX.Add(Math.Round(HelperMethods.GetDouble(cell, "X_1X"), 6));
                data.IntrafieldY.Add(Math.Round(HelperMethods.GetDouble(cell, "Y_1X"), 6));
            }

            return data;
        }

        private static List<XElement> FindMatchingCells(
            List<XElement> cells,
            string mark,
            string orient,
            bool exactLabel)
        {
            return cells.Where(cell =>
            {
                string label = ((string?)cell.Element("LABEL") ?? string.Empty).Trim();
                string cellOrient = ((string?)cell.Element("ORIENT") ?? string.Empty).Trim().ToLowerInvariant();

                bool labelMatch = exactLabel
                    ? string.Equals(label, mark, StringComparison.OrdinalIgnoreCase)
                    : label.Contains(mark, StringComparison.OrdinalIgnoreCase);

                return labelMatch && string.Equals(cellOrient, orient, StringComparison.OrdinalIgnoreCase);
            }).ToList();
        }

        public static List<IntelMarkSndsData> CheckForMarkPlacementAndConvertToAsmlMark(List<IntelMarkSndsData> markDataList)
        {
            // Check if there are exactly 2 sets of IntelMarkSndsData
            if (markDataList.Count == 2)
            {
                // Decode and update MarkType for the first set
                markDataList[0].MarkType = new MarkDecoder().DecodeAsmlMarkFromIntelMark(markDataList[0].MarkType!);
                markDataList[0].MarkType = markDataList[0].MarkType!.Replace("X/Y", "X");

                // Decode and update MarkType for the second set
                markDataList[1].MarkType = new MarkDecoder().DecodeAsmlMarkFromIntelMark(markDataList[1].MarkType!);
                markDataList[1].MarkType = markDataList[1].MarkType!.Replace("X/Y", "Y");
            }
            else
            {
                // Decode MarkType for all other cases
                foreach (var data in markDataList)
                {
                    data.MarkType = new MarkDecoder().DecodeAsmlMarkFromIntelMark(data.MarkType!);
                }
            }

            return RemoveDuplicateMarkData(markDataList);
        }

        private static List<IntelMarkSndsData> RemoveDuplicateMarkData(List<IntelMarkSndsData> markDataList)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var deduped = new List<IntelMarkSndsData>();

            foreach (var markData in markDataList)
            {
                string signature = BuildMarkSignature(markData);
                if (seen.Add(signature))
                    deduped.Add(markData);
            }

            return deduped;
        }

        private static string BuildMarkSignature(IntelMarkSndsData markData)
        {
            string markType = (markData.MarkType ?? string.Empty).Trim();

            var xs = markData.IntrafieldX ?? [];
            var ys = markData.IntrafieldY ?? [];
            int count = Math.Min(xs.Count, ys.Count);

            var points = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                points.Add($"{xs[i]:F6},{ys[i]:F6}");
            }

            points.Sort(StringComparer.Ordinal);
            return $"{markType}|{string.Join(";", points)}";
        }
    }
}
