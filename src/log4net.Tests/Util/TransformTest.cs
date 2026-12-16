#region Apache License
//
// Licensed to the Apache Software Foundation (ASF) under one or more 
// contributor license agreements. See the NOTICE file distributed with
// this work for additional information regarding copyright ownership. 
// The ASF licenses this file to you under the Apache License, Version 2.0
// (the "License"); you may not use this file except in compliance with 
// the License. You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.
//
#endregion

using System;
using System.Text;
using System.Xml;
using log4net.Util;
using Xunit;

namespace log4net.Tests.Util;

public class TransformTest
{
  /// <summary>
  /// Verifies that a valid BMP character in the allowed XML 1.0 range (U+203B ※)
  /// is passed through unchanged.
  /// </summary>
  [Fact]
  public void MaskXmlInvalidCharactersAllowsJapaneseCharacters()
  {
    const string kome = "\u203B";
    Assert.Equal(kome, Transform.MaskXmlInvalidCharacters(kome, "?"));
  }

  /// <summary>
  /// Verifies that the NUL character (U+0000), which is illegal in XML 1.0,
  /// is replaced with the supplied mask string.
  /// </summary>
  [Fact]
  public void MaskXmlInvalidCharactersMasks0Char()
  {
    const string c = "\0";
    Assert.Equal("?", Transform.MaskXmlInvalidCharacters(c, "?"));
  }

  /// <summary>
  /// Verifies that a well-formed UTF-16 surrogate pair representing a supplementary
  /// character (U+1F511 🔑) is treated as a valid XML character and preserved intact.
  /// </summary>
  [Fact]
  public void MaskXmlInvalidCharactersPreservesValidSurrogatePair()
  {
    // U+1F511 KEY (🔑) — encoded as surrogate pair \uD83D\uDD11
    const string key = "\uD83D\uDD11";
    Assert.Equal(key, Transform.MaskXmlInvalidCharacters(key, "?"));
  }

  /// <summary>
  /// Verifies that a supplementary character embedded within plain ASCII text
  /// is preserved without corrupting the surrounding characters.
  /// </summary>
  [Fact]
  public void MaskXmlInvalidCharactersPreservesSupplementaryCharacterInContext()
  {
    // "admin🔑" — only the emoji is a surrogate pair; all other chars are BMP
    const string input = "admin\uD83D\uDD11";
    Assert.Equal(input, Transform.MaskXmlInvalidCharacters(input, "?"));
  }

  /// <summary>
  /// Verifies that a lone high surrogate (U+D800–U+DBFF) not followed by a
  /// low surrogate is malformed UTF-16 and is replaced with the mask string.
  /// </summary>
  [Fact]
  public void MaskXmlInvalidCharactersMasksLoneHighSurrogate()
  {
    // A lone high surrogate with no following low surrogate is illegal
    const string loneSurrogate = "\uD83D";
    Assert.Equal("?", Transform.MaskXmlInvalidCharacters(loneSurrogate, "?"));
  }

  /// <summary>
  /// Verifies that a lone low surrogate (U+DC00–U+DFFF) not preceded by a
  /// high surrogate is malformed UTF-16 and is replaced with the mask string.
  /// </summary>
  [Fact]
  public void MaskXmlInvalidCharactersMasksLoneLowSurrogate()
  {
    const string loneSurrogate = "\uDD11";
    Assert.Equal("?", Transform.MaskXmlInvalidCharacters(loneSurrogate, "?"));
  }

  /// <summary>
  /// Verifies current behaviour: a null input throws <see cref="ArgumentNullException"/>
  /// (delegated to the regex engine). Add a null-guard to <see cref="Transform.MaskXmlInvalidCharacters"/>
  /// if a graceful fallback is preferred.
  /// </summary>
  [Fact]
  public void MaskXmlInvalidCharactersNullInputThrowsArgumentNullException()
    => Assert.Throws<ArgumentNullException>(() => Transform.MaskXmlInvalidCharacters(null!, "?"));

  /// <summary>
  /// Verifies that text written as CDATA reads back unchanged when it holds the CDATA end marker.
  /// The brackets make the weighting choose CDATA; the marker at the very end takes its own branch.
  /// </summary>
  [Theory]
  [InlineData("<a><b><c><d>]]>")]
  [InlineData("<a><b><c><d>]]>x")]
  [InlineData("<a><b><c><d><e><f>]]>]]>")]
  [InlineData("<a><b><c><d><e><f>]]>x]]>y")]
  public void WriteEscapedXmlStringKeepsTextAroundCDataEnd(string text)
    => Assert.Equal(text, WriteEscapedXmlStringReadBack(text));

  /// <summary>
  /// Verifies that a look-alike of the CDATA end marker does not count as one: ignorable
  /// characters between the brackets are skipped by a linguistic search.
  /// </summary>
  [Theory]
  [InlineData("<a><b><c>]\u200D]>x")]
  [InlineData("<a><b><c>]\U000E0020]>x")]
  [InlineData("<a><b><c>]\U000E0100]>x")]
  [InlineData("<a><b><c><d><e>]]>x]\U000E0020]>y")]
  public void WriteEscapedXmlStringKeepsCDataEndLookAlike(string text)
    => Assert.Equal(text, WriteEscapedXmlStringReadBack(text));

  /// <summary>
  /// Verifies that the search does not depend on the culture: on ICU th-TH, every '&gt;' is a hit.
  /// </summary>
  [Fact]
  [SetCulture("th-TH")]
  public void WriteEscapedXmlStringIsCultureInvariant()
    => Assert.Equal("<order><id>42</id></order>", WriteEscapedXmlStringReadBack("<order><id>42</id></order>"));

  private static string WriteEscapedXmlStringReadBack(string text)
  {
    StringBuilder written = new();
    using (XmlWriter writer = XmlWriter.Create(written, new() { ConformanceLevel = ConformanceLevel.Fragment }))
    {
      writer.WriteStartElement("m");
      writer.WriteEscapedXmlString(text, "?");
      writer.WriteEndElement();
    }

    Assert.Contains("<![CDATA[", written.ToString(), StringComparison.Ordinal);
    XmlDocument document = new();
    document.LoadXml(written.ToString());
    return document.DocumentElement!.InnerText;
  }

  #region CountSubstrings tests (private method accessed via reflection)

  /// <summary>
  /// Resolves the private static <see cref="CountSubstrings"/> method once for all tests
  /// </summary>
  private static Func<string, string, int> CountSubstrings { get; } = (Func<string, string, int>)Delegate.CreateDelegate(
    typeof(Func<string, string, int>), typeof(Transform).NonPublicMethod(nameof(CountSubstrings)));

  /// <summary>
  /// Verifies that an empty text returns zero regardless of the substring.
  /// </summary>
  [Fact]
  public void CountSubstringsEmptyTextReturnsZero()
    => Assert.Equal(0, CountSubstrings("", "a"));

  /// <summary>
  /// Verifies that an empty substring returns zero regardless of the text.
  /// </summary>
  [Fact]
  public void CountSubstringsEmptySubstringReturnsZero()
    => Assert.Equal(0, CountSubstrings("abc", ""));

  /// <summary>
  /// Verifies that a substring not present in the text returns zero.
  /// </summary>
  [Fact]
  public void CountSubstringsNoMatchReturnsZero()
    => Assert.Equal(0, CountSubstrings("hello", "x"));

  /// <summary>
  /// Verifies that a single-character substring occurring once is counted correctly.
  /// </summary>
  [Fact]
  public void CountSubstringsSingleCharSingleMatchReturnsOne()
    => Assert.Equal(1, CountSubstrings("hello", "h"));

  /// <summary>
  /// Verifies that a single-character substring occurring multiple times is counted correctly.
  /// </summary>
  [Fact]
  public void CountSubstringsSingleCharMultipleMatchesReturnsCorrectCount()
    => Assert.Equal(3, CountSubstrings("banana", "a"));

  /// <summary>
  /// Verifies counting of XML special characters as used by <c>WriteEscapedXmlString</c>.
  /// </summary>
  [Theory]
  [InlineData("<hello><world>", "<", 2)]
  [InlineData("<hello><world>", ">", 2)]
  [InlineData("a&amp;&amp;b", "&", 2)]
  public void CountSubstringsXmlSpecialCharsReturnsCorrectCount(string text, string substring, int expected)
    => Assert.Equal(expected, CountSubstrings(text, substring));

  /// <summary>
  /// Verifies that the CDATA end token <c>]]&gt;</c> is counted correctly as a multi-character substring.
  /// </summary>
  [Fact]
  public void CountSubstringsCdataEndReturnsCorrectCount()
    => Assert.Equal(2, CountSubstrings("foo]]>bar]]>baz", "]]>"));

  /// <summary>
  /// Verifies that non-overlapping occurrences are counted and overlapping ones are not,
  /// consistent with the method's documented assumption.
  /// </summary>
  [Fact]
  public void CountSubstringsNonOverlappingReturnsCorrectCount()
    => Assert.Equal(2, CountSubstrings("aaaa", "aa"));

  /// <summary>
  /// Verifies that a substring equal to the entire text counts as one match.
  /// </summary>
  [Fact]
  public void CountSubstringsSubstringEqualsTextReturnsOne()
    => Assert.Equal(1, CountSubstrings("]]>", "]]>"));
  #endregion
}