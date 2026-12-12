using System.Text;
using System.Xml;

namespace FossilAR.AI.Utilities
{
    internal static class SpeechMarkup
    {
        const string SsmlNamespace = "http://www.w3.org/2001/10/synthesis";

        // Prepara l'SSML con lingua, voce e testo. XmlWriter gestisce i caratteri speciali.
        // Formato necessario per comunicare con Azure Speech
        internal static string Build(string text, string voice)
        {
            var ssml = new StringBuilder();
            using (var writer = XmlWriter.Create(ssml, new XmlWriterSettings { OmitXmlDeclaration = true }))
            {
                writer.WriteStartElement("speak", SsmlNamespace);
                writer.WriteAttributeString("version", "1.0");
                writer.WriteAttributeString("xml", "lang", null, "it-IT");
                writer.WriteStartElement("voice", SsmlNamespace);
                writer.WriteAttributeString("name", voice);
                writer.WriteString(text);
                writer.WriteEndElement();
                writer.WriteEndElement();
            }
            return ssml.ToString();
        }
    }
}
