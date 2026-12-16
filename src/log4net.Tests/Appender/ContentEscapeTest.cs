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
using System.Linq;
using System.Text;

using log4net.Appender;
using log4net.Core;
using log4net.Layout;

using Xunit;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for the internal <c>ContentEscape</c> helper.
/// </summary>
public class ContentEscapeTest
{
  private static readonly Type _contentEscape =
    typeof(TelnetAppender).Assembly.NonPublicType("log4net.Appender.Internal.ContentEscape");

  /// <summary>
  /// An unpaired surrogate cannot be encoded, and an encoder that throws costs the event. The
  /// input is built here rather than in the attribute: an attribute argument lives in metadata as
  /// UTF-8, so the compiler would replace the surrogate with U+FFFD before the test ran.
  /// </summary>
  [Theory]
  [InlineData(0xd800)]
  [InlineData(0xdbff)]
  [InlineData(0xdc00)]
  [InlineData(0xdfff)]
  public void UnpairedSurrogatesAreEscaped(int surrogate)
  {
    string input = "before" + (char)surrogate + "after";

    Assert.Equal($@"before\u{surrogate:x4}after", EscapeUnpairedSurrogates(input));
  }

  /// <summary>Every one of them, not just the first.</summary>
  [Fact]
  public void EveryUnpairedSurrogateIsEscaped()
    => Assert.Equal(@"a\ud800b\udc00c",
      EscapeUnpairedSurrogates("a" + (char)0xd800 + "b" + (char)0xdc00 + "c"));

  /// <summary>A valid pair is one character and must survive untouched.</summary>
  [Fact]
  public void ValidSurrogatePairsAreLeftAlone()
    => Assert.Equal("emoji \U0001F600 here", EscapeUnpairedSurrogates("emoji \U0001F600 here"));

  /// <summary>The common case takes a fast path that must not alter anything.</summary>
  [Theory]
  [InlineData("")]
  [InlineData("plain ascii")]
  [InlineData("Schönwetter 你好")]
  public void MessagesWithoutSurrogatesAreUnchanged(string message)
    => Assert.Equal(message, EscapeUnpairedSurrogates(message));

  /// <summary>What the encoding carries is untouched, what it cannot is a visible escape.</summary>
  [Theory]
  [InlineData("a\uff1cb", @"a\uff1cb")]
  [InlineData("Sch\u00f6n", "Sch\u00f6n")]
  [InlineData("\U0001f600", @"\ud83d\ude00")]
  public void TextIsEscapedForTheEncoding(string text, string expected)
    => Assert.Equal(expected, EscapeUnencodableText(text, Encoding.GetEncoding("iso-8859-1")));

  /// <summary>Only the fallback differs: same code page, same preamble, the original untouched.</summary>
  [Fact]
  public void TheCopyDiffersOnlyInItsFallback()
  {
    UTF8Encoding original = new(encoderShouldEmitUTF8Identifier: true);
    EncoderFallback fallback = original.EncoderFallback;

    Encoding copy = WithEscapingFallback(original);

    Assert.Equal(original.CodePage, copy.CodePage);
    Assert.Equal(original.GetPreamble(), copy.GetPreamble());
    Assert.NotSame(fallback, copy.EncoderFallback);
    Assert.Same(fallback, original.EncoderFallback);
  }

  /// <summary>On .NET the sealed UTF-8 singleton has a <c>Clone</c> of its own.</summary>
  [Fact]
  public void TheSealedUtf8KeepsItsPreamble()
    => Assert.Equal(Encoding.UTF8.GetPreamble(), WithEscapingFallback(Encoding.UTF8).GetPreamble());

  /// <summary>ISO-2022 is not supported; this pins what ordinary text does today.</summary>
  [Fact]
  public void AStatefulEncodingKeepsItsText()
    => Assert.Equal("\u3042 \uff1c\\ud83d\\ude00",
      EscapeUnencodableText("\u3042 \uff1c\U0001f600", TestEncodings.Get("iso-2022-jp")));

  /// <summary>
  /// An encoding without a backslash cannot write the escape. It writes <c>?</c>, never a best fit:
  /// U+FF1C must not become <c>&lt;</c>.
  /// </summary>
  [Fact]
  public void AnEncodingWithoutABackslashWritesAQuestionMark()
    => Assert.Equal("a?b?c?d", EscapeUnencodableText("a\uff1cb@c\\d", TestEncodings.Get("x-IA5-German")));

  /// <summary>An extra layout such as a category gets the same escape as the main layout.</summary>
  [Fact]
  public void AnExtraLayoutEscapesUnpairedSurrogates()
  {
    PatternLayout layout = new("[%message]");
    layout.ActivateOptions();
    LoggingEvent loggingEvent = new(typeof(ContentEscapeTest), null, nameof(ContentEscapeTest), Level.Info,
      "a\ud83db \U0001F600", null);

    Assert.Equal("[a\\ud83db \U0001F600]", FormatWithEscapedSurrogates(layout, loggingEvent));
  }

  /// <summary>A CR without LF becomes <c>\r</c>; a CRLF is a line end and stays.</summary>
  [Theory]
  [InlineData("plain", "plain")] // NoCarriageReturn
  [InlineData("a\rb", @"a\rb")] // ACarriageReturnInside
  [InlineData("a\r", @"a\r")] // ACarriageReturnAtTheEnd
  [InlineData("a\r\nb", "a\r\nb")] // ACarriageReturnBeforeALineFeed
  [InlineData("\r\r\n", "\\r\r\n")] // TwoCarriageReturnsBeforeALineFeed
  public void LoneCarriageReturnsAreEscaped(string message, string expected)
    => Assert.Equal(expected, EscapeLoneCarriageReturns(message));

  /// <summary>Text that fits comes back unchanged, with its encoded length.</summary>
  [Fact]
  public void TextThatFitsIsNotCut()
  {
    string result = TruncateToBytes("hello", Encoding.ASCII, 5, out int byteCount);

    Assert.Equal("hello", result);
    Assert.Equal(5, byteCount);
  }

  /// <summary>The marker counts against the budget.</summary>
  [Fact]
  public void TheMarkerIsPartOfTheBudget()
  {
    string result = TruncateToBytes(new string('a', 1000), Encoding.ASCII, 512, out int byteCount);

    Assert.Equal(new string('a', 498) + "...[truncated]", result);
    Assert.Equal(512, byteCount);
  }

  /// <summary>A cut inside a three byte character would decode as the replacement character.</summary>
  [Fact]
  public void ACutKeepsMultiByteCharactersWhole()
  {
    string result = TruncateToBytes(new string('\u3042', 1000), Encoding.UTF8, 516, out int byteCount);

    // 516 bytes hold the 14 byte marker and 167 of the three byte characters, one byte stays unused.
    Assert.Equal(new string('\u3042', 167) + "...[truncated]", result);
    Assert.Equal(515, byteCount);
  }

  /// <summary>The same for the two halves of a surrogate pair.</summary>
  [Fact]
  public void ACutKeepsSurrogatePairsWhole()
  {
    string result = TruncateToBytes(string.Concat(Enumerable.Repeat("\U0001F600", 1000)), Encoding.UTF8, 516,
      out int byteCount);

    Assert.Equal(string.Concat(Enumerable.Repeat("\U0001F600", 125)) + "...[truncated]", result);
    Assert.Equal(514, byteCount);
  }

  /// <summary>A pair across the boundary of the chunks the cut works in stays whole.</summary>
  [Fact]
  public void APairAcrossAChunkBoundaryStaysWhole()
  {
    string text = "a" + string.Concat(Enumerable.Repeat("\U0001F600", 1000));

    string result = TruncateToBytes(text, Encoding.UTF8, 3015, out int byteCount);

    Assert.Equal("a" + string.Concat(Enumerable.Repeat("\U0001F600", 750)) + "...[truncated]", result);
    Assert.Equal(3015, byteCount);
  }

  /// <summary>A budget larger than the encoder's buffer is filled across several rounds.</summary>
  [Fact]
  public void ABudgetAboveTheBufferIsFilled()
  {
    string result = TruncateToBytes(new string('a', 10000), Encoding.ASCII, 5000, out int byteCount);

    Assert.Equal(new string('a', 4986) + "...[truncated]", result);
    Assert.Equal(5000, byteCount);
  }

  /// <summary>
  /// Latin-1 escapes a pair as two <c>\uXXXX</c>, 12 bytes. When only part of that fits, the pair goes whole.
  /// </summary>
  [Fact]
  public void AnEscapedPairThatOnlyPartlyFitsGoesWhole()
  {
    Encoding latin1 = WithEscapingFallback(Encoding.GetEncoding("iso-8859-1"));
    string text = string.Concat(Enumerable.Repeat("\U0001F600", 10));

    string result = TruncateToBytes(text, latin1, 32, out int byteCount);

    Assert.Equal("\U0001F600...[truncated]", result);
    Assert.Equal(26, byteCount);
  }

  /// <summary>A pair whose escape is only partly written at a chunk boundary is dropped whole.</summary>
  [Fact]
  public void APartlyEscapedPairAtAChunkBoundaryIsDroppedWhole()
  {
    Encoding latin1 = WithEscapingFallback(Encoding.GetEncoding("iso-8859-1"));
    string text = new string('a', 1023) + string.Concat(Enumerable.Repeat("\U0001F600", 10));

    // 1023 bytes of text, 8 to spare for a pair whose escape takes 12.
    string result = TruncateToBytes(text, latin1, 1045, out int byteCount);

    Assert.Equal(new string('a', 1023) + "...[truncated]", result);
    Assert.Equal(1037, byteCount);
  }

  /// <summary>
  /// A high surrogate held back at a chunk boundary is not kept, even when its replacement character
  /// would fit where the pair does not.
  /// </summary>
  [Fact]
  public void AHighSurrogateHeldBackAtAChunkBoundaryIsNotKept()
  {
    string text = new string('a', 1023) + string.Concat(Enumerable.Repeat("\U0001F600", 10));

    // 1023 bytes of text, 3 to spare: U+FFFD for a lone half would fit, the pair's 4 bytes do not.
    string result = TruncateToBytes(text, Encoding.UTF8, 1040, out int byteCount);

    Assert.Equal(new string('a', 1023) + "...[truncated]", result);
    Assert.Equal(1037, byteCount);
  }

  /// <summary>A budget below the marker never throws: the text goes, the marker stays.</summary>
  [Fact]
  public void ABudgetBelowTheMarkerGivesTheMarkerAlone()
  {
    string result = TruncateToBytes(new string('a', 100), Encoding.ASCII, 10, out int byteCount);

    Assert.Equal("...[truncated]", result);
    Assert.Equal(14, byteCount);
  }

  /// <summary>Room for the marker but not for the first character is the same case.</summary>
  [Fact]
  public void ABudgetTooSmallForTheFirstCharacterGivesTheMarkerAlone()
  {
    string result = TruncateToBytes(new string('\u3042', 10), Encoding.UTF8, 16, out int byteCount);

    Assert.Equal("...[truncated]", result);
    Assert.Equal(14, byteCount);
  }

  /// <summary>
  /// A code page encoder that runs out of room inside the escape of a pair counts the first half as
  /// written. With room for a whole chunk that happens once, at the cut, and not in every chunk.
  /// </summary>
  [Fact]
  public void EscapedPairsDoNotMakeTheCutMeasureTheTextAgainAndAgain()
  {
    MeasuringEncoding windows1252 = new(WithEscapingFallback(TestEncodings.Get("windows-1252")));
    string unit = "a\U0001F600";

    // 13 bytes a unit: 7691 units and one more 'a' are 99984 bytes, the marker 14.
    string result = TruncateToBytes(string.Concat(Enumerable.Repeat(unit, 20000)), windows1252, 100000,
      out int byteCount);

    Assert.Equal(string.Concat(Enumerable.Repeat(unit, 7691)) + "a...[truncated]", result);
    Assert.Equal(99998, byteCount);
    // The text, the marker and the cut, then a few corrections at the cut. It was 25 and grew with the budget.
    Assert.True(windows1252.WholeTextMeasurements <= 9);
  }

  /// <summary>A cut inside a CDATA section closes it, so the next record is not read as its text.</summary>
  [Fact]
  public void ACutInsideACDataSectionClosesIt()
  {
    string result = TruncateToBytes("<m><![CDATA[" + new string('a', 1000), Encoding.ASCII, 100, out int byteCount);

    Assert.Equal("<m><![CDATA[" + new string('a', 71) + "...[truncated]]]>", result);
    Assert.Equal(100, byteCount);
  }

  /// <summary>A cut inside the end of a section has not closed it yet.</summary>
  [Fact]
  public void ACutInsideTheEndOfACDataSectionClosesIt()
  {
    string text = "<![CDATA[" + new string('a', 72) + "]]>" + new string('b', 100);

    string result = TruncateToBytes(text, Encoding.ASCII, 100, out int byteCount);

    Assert.Equal("<![CDATA[" + new string('a', 72) + "]]...[truncated]]]>", result);
    Assert.Equal(100, byteCount);
  }

  /// <summary>After a closed section the cut adds the marker alone.</summary>
  [Fact]
  public void ACutAfterAClosedCDataSectionAddsTheMarkerAlone()
  {
    string result = TruncateToBytes("<![CDATA[x]]>" + new string('a', 1000), Encoding.ASCII, 100, out int byteCount);

    Assert.Equal("<![CDATA[x]]>" + new string('a', 70) + "...[truncated]", result);
    Assert.Equal(97, byteCount);
  }

  /// <summary>A closed section does not hide a later one that the cut leaves open.</summary>
  [Fact]
  public void ACutInsideASecondCDataSectionClosesIt()
  {
    string result = TruncateToBytes("<![CDATA[a]]><![CDATA[" + new string('b', 1000), Encoding.ASCII, 100, out int byteCount);

    Assert.Equal("<![CDATA[a]]><![CDATA[" + new string('b', 61) + "...[truncated]]]>", result);
    Assert.Equal(100, byteCount);
  }

  /// <summary>Two closed sections before the cut need no end.</summary>
  [Fact]
  public void ACutAfterTwoClosedCDataSectionsAddsTheMarkerAlone()
  {
    string result = TruncateToBytes("<![CDATA[a]]>x<![CDATA[b]]>" + new string('y', 1000), Encoding.ASCII, 100, out int byteCount);

    Assert.Equal("<![CDATA[a]]>x<![CDATA[b]]>" + new string('y', 56) + "...[truncated]", result);
    Assert.Equal(97, byteCount);
  }

  /// <summary>A section that starts after the cut is not in the record, so nothing is closed.</summary>
  [Fact]
  public void ACutBeforeTheFirstCDataSectionAddsTheMarkerAlone()
  {
    string result = TruncateToBytes(new string('a', 1000) + "<![CDATA[x]]>", Encoding.ASCII, 100, out int byteCount);

    Assert.Equal(new string('a', 83) + "...[truncated]", result);
    Assert.Equal(97, byteCount);
  }

  /// <summary>The search for a section is ordinal: a soft hyphen inside the token is not ignored.</summary>
  [Fact]
  public void ASoftHyphenInsideTheTokenIsNotACDataStart()
  {
    string result = TruncateToBytes("<![CD" + (char)0xAD + "ATA[" + new string('a', 1000), Encoding.UTF8, 100, out int byteCount);

    Assert.EndsWith("a...[truncated]", result, StringComparison.Ordinal);
    Assert.Equal(100, byteCount);
  }

  /// <summary>The same after a closed section, where the search runs in the kept text.</summary>
  [Fact]
  public void ASoftHyphenTokenAfterAClosedCDataSectionIsNotAStart()
  {
    string result = TruncateToBytes("<![CDATA[x]]><![CD" + (char)0xAD + "ATA[" + new string('a', 1000), Encoding.UTF8, 100, out int _);

    Assert.EndsWith("a...[truncated]", result, StringComparison.Ordinal);
  }

  private static Encoding WithEscapingFallback(Encoding encoding)
    => _contentEscape.Invoke<Encoding>(nameof(WithEscapingFallback), [encoding]);

  private static string EscapeUnencodableText(string message, Encoding encoding)
    => _contentEscape.Invoke<string>(nameof(EscapeUnencodableText), [message, encoding]);

  private static string EscapeUnpairedSurrogates(string message)
    => _contentEscape.Invoke<string>(nameof(EscapeUnpairedSurrogates), [message]);

  private static string EscapeLoneCarriageReturns(string message)
    => _contentEscape.Invoke<string>(nameof(EscapeLoneCarriageReturns), [message]);

  private static string TruncateToBytes(string text, Encoding encoding, int maxBytes, out int byteCount)
  {
    object?[] arguments = [text, encoding, maxBytes, 0];
    string result = _contentEscape.Invoke<string>(nameof(TruncateToBytes), arguments);
    byteCount = (int)arguments[3]!;
    return result;
  }

  private static string FormatWithEscapedSurrogates(LayoutSkeleton layout, LoggingEvent loggingEvent)
    => _contentEscape.Invoke<string>(nameof(FormatWithEscapedSurrogates), [layout, loggingEvent]);

  /// <summary>Counts how often the byte length of a whole string is asked for.</summary>
  private sealed class MeasuringEncoding(Encoding inner) : Encoding
  {
    internal int WholeTextMeasurements { get; private set; }

    /// <inheritdoc/>
    public override int GetByteCount(string s)
    {
      WholeTextMeasurements++;
      return inner.GetByteCount(s);
    }

    /// <inheritdoc/>
    public override int GetByteCount(char[] chars, int index, int count) => inner.GetByteCount(chars, index, count);

    /// <inheritdoc/>
    public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex)
      => inner.GetBytes(chars, charIndex, charCount, bytes, byteIndex);

    /// <inheritdoc/>
    public override int GetCharCount(byte[] bytes, int index, int count) => inner.GetCharCount(bytes, index, count);

    /// <inheritdoc/>
    public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex)
      => inner.GetChars(bytes, byteIndex, byteCount, chars, charIndex);

    /// <inheritdoc/>
    public override int GetMaxByteCount(int charCount) => inner.GetMaxByteCount(charCount);

    /// <inheritdoc/>
    public override int GetMaxCharCount(int byteCount) => inner.GetMaxCharCount(byteCount);

    /// <inheritdoc/>
    public override Encoder GetEncoder() => inner.GetEncoder();
  }
}
