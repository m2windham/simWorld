using System;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace SimWorld.Sim
{
    /// <summary>
    /// The save format's version, written at the head of every save (RimWorld: <c>ScribeMetaHeaderUtility</c>,
    /// which writes a <c>&lt;meta&gt;</c> node with the <c>gameVersion</c> ahead of the game itself and reads it
    /// back before loading anything).
    ///
    /// <para/><b>What it is for.</b> Until this existed, every save carried no version at all, and keeping old
    /// saves loading rested on each change remembering to give a new field a default. That still holds and
    /// still matters: a save from before a field is read with the field's default, field by field, as it always
    /// was. What the version adds is the one case defaults cannot answer: a save written by a <i>newer</i> build
    /// than the one reading it. Its fields may mean things this build does not know, and loading it "as far as
    /// it can" would hand the player a quietly broken town. RimWorld warns and lets the player try; this port
    /// refuses with a plain sentence the host shows as is (<see cref="NewerSaveMessage"/>), because a town that
    /// loads wrong and is then saved over is lost for good, and saying no costs the player nothing.
    ///
    /// <para/><b>How to use it.</b> Bump <see cref="Current"/> when a change makes saves that an older build
    /// would misread. Code that must treat an older save differently asks
    /// <see cref="ScribeLoader.LoadedSaveVersion"/> while loading. A save with no header is version
    /// <see cref="Unversioned"/>: every save made before this was added.
    /// </summary>
    public static class SaveVersion
    {
        /// <summary>The version this build writes. 1 is the first versioned format: the format every earlier
        /// save already used, plus this header.</summary>
        public const int Current = 1;

        /// <summary>The version of a save with no header: every save written before the header existed.</summary>
        public const int Unversioned = 0;

        /// <summary>The header node, a sibling written ahead of the saved root (RimWorld's own name for it).</summary>
        public const string MetaNode = "meta";

        /// <summary>The version element inside <see cref="MetaNode"/>.</summary>
        public const string VersionNode = "saveVersion";

        /// <summary>What the player is told when a save is too new to load. Plain, and it says what to do.</summary>
        public const string NewerSaveMessage = "This save comes from a newer version of the game. Update the game to load it.";

        /// <summary>Writes the header as the first child of the document element. Called by
        /// <see cref="ScribeSaver"/> for every save, before the root.</summary>
        internal static void WriteHeader(XmlWriter writer)
        {
            writer.WriteStartElement(MetaNode);
            writer.WriteElementString(VersionNode, Current.ToString(CultureInfo.InvariantCulture));
            writer.WriteEndElement();
        }

        /// <summary>
        /// The version recorded in a parsed save, <see cref="Unversioned"/> when it has no header. A header whose
        /// version is not a whole number is treated as newer than any build (<see cref="int.MaxValue"/>): a format
        /// this build cannot even read the version of is not one it should guess at.
        /// </summary>
        public static int ReadFrom(XDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            XElement? version = document.Root?.Element(MetaNode)?.Element(VersionNode);
            return version == null ? Unversioned : Parse(version.Value);
        }

        /// <summary>
        /// The version recorded in save text, read from the head of the document without parsing the rest, so a
        /// host listing saves can mark one it cannot open without loading a whole town to find out. Throws
        /// <see cref="ScribeException"/> when the text is not XML.
        /// </summary>
        public static int ReadFrom(string xml)
        {
            if (xml == null) throw new ArgumentNullException(nameof(xml));
            try
            {
                return ReadHeader(xml);
            }
            catch (XmlException e)
            {
                throw new ScribeException("Save is not valid XML: " + e.Message);
            }
        }

        /// <summary>Whether a save of version <paramref name="version"/> is too new for this build to load.</summary>
        public static bool IsNewer(int version) => version > Current;

        private static int ReadHeader(string xml)
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true });
            // Document element.
            if (reader.MoveToContent() != XmlNodeType.Element) return Unversioned;
            if (reader.IsEmptyElement) return Unversioned;
            reader.Read();
            // The header, when there is one, is the document element's first child.
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != MetaNode) return Unversioned;
            if (reader.IsEmptyElement) return Unversioned;
            reader.Read();
            while (reader.MoveToContent() == XmlNodeType.Element)
            {
                if (reader.LocalName == VersionNode) return Parse(reader.ReadElementContentAsString());
                reader.Skip();
            }
            return Unversioned;
        }

        private static int Parse(string text) =>
            int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v >= 0 ? v : int.MaxValue;
    }
}
