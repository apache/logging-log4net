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
using log4net.Appender;
using Xunit;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for the internal <c>MailBodies</c> helper.
/// </summary>
public sealed class MailBodiesTest
{
  private const string Euro = "€";

  private const string Emoji = "\U0001F600";

  private static readonly Type _mailBodies =
    typeof(SmtpPickupDirAppender).Assembly.NonPublicType("log4net.Appender.Internal.MailBodies");

  /// <summary>
  /// RFC 5322 allows 998 octets per line, the line break excluded.
  /// </summary>
  [Theory]
  [InlineData(998, true)]
  [InlineData(999, false)]
  public void AnAsciiLineFitsUpTo998Octets(int length, bool fits)
    => Assert.Equal(fits, FitsEightBit(new string('a', length)));

  /// <summary>
  /// The line break does not count against the limit, a CR before the LF included.
  /// </summary>
  [Theory]
  [InlineData(998, "\n", true)] // LfAfter998
  [InlineData(999, "\n", false)] // LfAfter999
  [InlineData(998, "\r\n", true)] // CrLfAfter998
  [InlineData(999, "\r\n", false)] // CrLfAfter999
  public void TheLineBreakDoesNotCount(int length, string lineBreak, bool fits)
    => Assert.Equal(fits, FitsEightBit(new string('a', length) + lineBreak + "next" + lineBreak));

  /// <summary>
  /// A Cyrillic letter is two octets: 500 of them are 1000 octets.
  /// </summary>
  [Theory]
  [InlineData(499, true)]
  [InlineData(500, false)]
  public void CyrillicLettersCountTwoOctets(int count, bool fits)
    => Assert.Equal(fits, FitsEightBit(Repeat("я", count)));

  /// <summary>
  /// The limit is in UTF-8 octets, not characters: 333 euro signs are 999 octets.
  /// </summary>
  [Theory]
  [InlineData(332, true)]
  [InlineData(333, false)]
  public void EuroSignsCountThreeOctets(int count, bool fits)
    => Assert.Equal(fits, FitsEightBit(Repeat(Euro, count)));

  /// <summary>
  /// A character outside the BMP is four octets: 249 of them plus 2 are 998 octets.
  /// </summary>
  [Theory]
  [InlineData(249, true)]
  [InlineData(250, false)]
  public void EmojiCountFourOctets(int count, bool fits)
    => Assert.Equal(fits, FitsEightBit(Repeat(Emoji, count) + "aa"));

  /// <summary>
  /// An unpaired surrogate is written as U+FFFD, three octets: 332 euro signs, it and one more are 1000.
  /// </summary>
  [Fact]
  public void AnUnpairedSurrogateCountsThreeOctets()
    => Assert.False(FitsEightBit(Repeat(Euro, 332) + "\uD83D" + "a"));

  /// <summary>
  /// 8bit forbids a NUL (RFC 2045 2.8).
  /// </summary>
  [Fact]
  public void ANulDoesNotFit()
    => Assert.False(FitsEightBit("a\0b"));

  /// <summary>
  /// Short lines fit however long the body is.
  /// </summary>
  [Theory]
  [InlineData("\n")] // ShortLfLinesFit
  [InlineData("\r\n")] // ShortCrLfLinesFit
  public void ShortLinesFit(string lineBreak)
    => Assert.True(FitsEightBit(string.Join(lineBreak, Enumerable.Repeat(new string('a', 500), 3)) + lineBreak));

  private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

  private static bool FitsEightBit(string body) => _mailBodies.Invoke<bool>(nameof(FitsEightBit), [body]);
}
