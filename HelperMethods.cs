using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Xml.XPath;

namespace SsoTemplateFileGenerator
{
    public static class HelperMethods
    {
        public static XElement SelectRequiredNode(XElement xmlNode, string xPath, string? errorMessage = null, params string[] args)
        {
            VerifyNotNull(xmlNode, "Attempted to SelectRequiredNode with xPath={0} using a null parent node", xPath);
            XElement? xElement = xmlNode.XPathSelectElement(xPath);
            if (xElement == null)
            {
                if (string.IsNullOrEmpty(errorMessage))
                {
                    throw new Exception($"XPath '{xPath}' does not exist on node '{xmlNode.Name.LocalName}'.");
                }

                throw new Exception(errorMessage);
            }

            return xElement;
        }

        public static void VerifyNotNull(XNode xmlNode, string? errorMessage = null, params string[] args)
        {
            if (xmlNode == null)
            {
                if (string.IsNullOrEmpty(errorMessage))
                {
                    throw new Exception("Encountered a null XmlNode.");
                }

                throw new Exception(errorMessage);
            }
        }

        public static XElement? XPathSelectElement(this XNode node, string expression)
        {
            return node.XPathSelectElement(expression, null);
        }

        public static XElement SelectEitherRequiredNode(XElement xmlNode, string xPath1, string xPath2)
        {
            VerifyNotNull(xmlNode, "Attempted to SelectEitherRequiredNode with xPath1={0}/xpath2={1} using a null parent node", xPath1, xPath2);
            XElement? xElement = xmlNode.XPathSelectElement(xPath1);
            if (xElement == null)
            {
                xElement = SelectRequiredNode(xmlNode, xPath2, "Neither XPath='{0}' nor XPath='{1}' exist on node '{2}'.", xPath1, xPath2, xmlNode.Name.LocalName);
            }

            return xElement;
        }

        public static int GetInt(XElement xmlNode, string xPath)
        {
            string @string = GetString(xmlNode, xPath);
            try
            {
                return int.Parse(@string, CultureInfo.InvariantCulture);
            }
            catch (Exception innerException)
            {
                throw new FormatException("Failed to convert value '" + @string + "' to an integer for XPath '" + xPath + "'.", innerException);
            }
        }

        public static string GetString(XElement xmlNode, string xPath)
        {
            return SelectRequiredNode(xmlNode, xPath, null, Array.Empty<string>()).Value ?? "";
        }

        public static IEnumerable<XElement> SelectRequiredNodeList(XElement xmlNode, string xPath, string? errorMessage = null, params string[] args)
        {
            VerifyNotNull(xmlNode, "Attempted to SelectRequiredNodeList with xPath={0} using a null parent node", xPath);
            IEnumerable<XElement> enumerable = xmlNode.XPathSelectElements(xPath);
            return enumerable;
        }

        public static double GetDouble(XElement xmlNode, string xPath)
        {
            string @string = GetString(xmlNode, xPath);
            try
            {
                return double.Parse(@string);
            }
            catch (Exception innerException)
            {
                throw new FormatException("Failed to convert value '" + @string + "' to a double for XPath '" + xPath + "'.", innerException);
            }
        }
    }
}
