using System.IO;
using System.Xml;
using System.Xml.Serialization;

namespace SsoTemplateFileGenerator
{
    /// <summary>
    /// Builds and writes the ADELalignmentSamplingScheme XML file from selected field centers
    /// and alignment mark data.
    /// </summary>
    public static class AlignmentSamplingSchemeXmlWriter
    {
        private const string XmlNamespace =
            "http://www.asml.com/XMLSchema/MT/Generic/ADELalignmentSamplingScheme/v1.0";

        private const double WaferRadiusMm = 150.0;

        /// <summary>
        /// Builds the in-memory object model for the sampling scheme.
        /// </summary>
        /// <param name="selectedFields">Ordered list of selected field centers (mm).</param>
        /// <param name="markDataList">Intrafield mark data; one entry per mark type.</param>
        /// <param name="parameters">Sampling parameters (model, recipe name, etc.).</param>
        /// <param name="markAssignments">
        /// Per-mark-type balanced random slot assignments.
        /// markAssignments[markTypeIdx][fieldIdx] = slot index into that mark's unique positions.
        /// </param>
        /// <param name="edgeClearanceMm">Used to skip marks whose absolute position falls outside the usable radius.</param>
        public static AlignmentSamplingScheme Build(
            List<(double X, double Y)> selectedFields,
            List<IntelMarkSndsData> markDataList,
            WaferSamplingParameters parameters,
            List<int[]> markAssignments,
            double edgeClearanceMm)
        {
            var now = DateTime.Now;
            var scheme = new AlignmentSamplingScheme
            {
                Header = new AlignmentSamplingSchemeHeader
                {
                    RecipeName      = parameters.RecipeName,
                    CreateTime      = now,
                    LastModifiedTime = now,
                    DocumentId      = Guid.NewGuid().ToString()
                }
            };

            var context = new SamplingSchemeContext
            {
                OptimizedForModel = parameters.OptimizedForModelString
            };

            var markList = new AlignmentMarkList();

            double usableRadius = WaferRadiusMm - edgeClearanceMm;

            for (int fieldIdx = 0; fieldIdx < selectedFields.Count; fieldIdx++)
            {
                var (fcx, fcy) = selectedFields[fieldIdx];

                for (int mIdx = 0; mIdx < markDataList.Count; mIdx++)
                {
                    var markData = markDataList[mIdx];
                    if (markData.IntrafieldX == null || markData.IntrafieldY == null) continue;

                    var uniquePositions = markData.IntrafieldX
                        .Zip(markData.IntrafieldY, (x, y) => (x, y))
                        .Distinct()
                        .ToList();
                    if (uniquePositions.Count == 0) continue;

                    // Pick this field's slot via the balanced random assignment.
                    int slot = markAssignments[mIdx][fieldIdx] % uniquePositions.Count;
                    var (ifx, ify) = uniquePositions[slot];

                    double markX = fcx + ifx;
                    double markY = fcy + ify;

                    // Skip marks whose absolute position falls outside the usable wafer area.
                    if (markX * markX + markY * markY > usableRadius * usableRadius) continue;

                    markList.Marks.Add(new AlignmentMark
                    {
                        MarkType = markData.MarkType ?? string.Empty,
                        MarkPosition = new MarkPosition
                        {
                            X = new PositionValue { Value = (decimal)Math.Round(markX, 6) },
                            Y = new PositionValue { Value = (decimal)Math.Round(markY, 6) }
                        },
                        FieldCenterPosition = new MarkPosition
                        {
                            X = new PositionValue { Value = (decimal)Math.Round(fcx, 6) },
                            Y = new PositionValue { Value = (decimal)Math.Round(fcy, 6) }
                        }
                    });
                }
            }

            scheme.SamplingSchemeSettings.SamplingSchemeList.Entry = new SamplingSchemeEntry
            {
                Context      = context,
                FineSettings = new AlignmentLayoutSettings { MarkList = markList }
            };

            return scheme;
        }

        /// <summary>
        /// Serializes the scheme to XML and writes it to <paramref name="filePath"/>.
        /// Matches the namespace/prefix style of the ASML example file (ns2: prefix).
        /// </summary>
        public static void WriteToFile(AlignmentSamplingScheme scheme, string filePath)
        {
            var ns = new XmlSerializerNamespaces();
            ns.Add("ns2", XmlNamespace);
            ns.Add("xsi", "http://www.w3.org/2001/XMLSchema-instance");

            var serializer = new XmlSerializer(typeof(AlignmentSamplingScheme));

            var settings = new XmlWriterSettings
            {
                Indent = true,
                IndentChars = "    ",
                Encoding = System.Text.Encoding.UTF8
            };

            using var writer = XmlWriter.Create(filePath, settings);
            serializer.Serialize(writer, scheme, ns);
        }

        /// <summary>
        /// Builds the scheme from scattered marks (farthest-point selection).
        /// </summary>
        public static AlignmentSamplingScheme BuildFromScattered(
            List<(double X, double Y)> allFields,
            List<IntelMarkSndsData> markDataList,
            List<List<ScatteredMark>> scatteredMarks,
            WaferSamplingParameters parameters)
        {
            var now = DateTime.Now;
            var scheme = new AlignmentSamplingScheme
            {
                Header = new AlignmentSamplingSchemeHeader
                {
                    RecipeName       = parameters.RecipeName,
                    CreateTime       = now,
                    LastModifiedTime = now,
                    DocumentId       = Guid.NewGuid().ToString()
                }
            };

            var context = new SamplingSchemeContext
            {
                OptimizedForModel = parameters.OptimizedForModelString
            };

            var markList = new AlignmentMarkList();

            for (int mIdx = 0; mIdx < scatteredMarks.Count && mIdx < markDataList.Count; mIdx++)
            {
                var markData = markDataList[mIdx];
                foreach (var sm in scatteredMarks[mIdx])
                {
                    var (fcx, fcy) = allFields[sm.FieldIndex];
                    markList.Marks.Add(new AlignmentMark
                    {
                        MarkType = markData.MarkType ?? string.Empty,
                        MarkPosition = new MarkPosition
                        {
                            X = new PositionValue { Value = (decimal)Math.Round(sm.WaferX, 6) },
                            Y = new PositionValue { Value = (decimal)Math.Round(sm.WaferY, 6) }
                        },
                        FieldCenterPosition = new MarkPosition
                        {
                            X = new PositionValue { Value = (decimal)Math.Round(fcx, 6) },
                            Y = new PositionValue { Value = (decimal)Math.Round(fcy, 6) }
                        }
                    });
                }
            }

            scheme.SamplingSchemeSettings.SamplingSchemeList.Entry = new SamplingSchemeEntry
            {
                Context      = context,
                FineSettings = new AlignmentLayoutSettings { MarkList = markList }
            };

            return scheme;
        }

        /// <summary>
        /// Convenience overload: builds and writes in one call.
        /// </summary>
        public static void BuildAndWrite(
            List<(double X, double Y)> selectedFields,
            List<IntelMarkSndsData> markDataList,
            WaferSamplingParameters parameters,
            List<int[]> markAssignments,
            double edgeClearanceMm,
            string filePath)
        {
            var scheme = Build(selectedFields, markDataList, parameters, markAssignments, edgeClearanceMm);
            WriteToFile(scheme, filePath);
        }

        /// <summary>
        /// Convenience overload for scattered marks: builds and writes in one call.
        /// </summary>
        public static void BuildAndWriteScattered(
            List<(double X, double Y)> allFields,
            List<IntelMarkSndsData> markDataList,
            List<List<ScatteredMark>> scatteredMarks,
            WaferSamplingParameters parameters,
            string filePath)
        {
            var scheme = BuildFromScattered(allFields, markDataList, scatteredMarks, parameters);
            WriteToFile(scheme, filePath);
        }
    }
}
