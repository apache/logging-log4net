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
using System.IO;

using log4net.Appender;
using log4net.Core;
using log4net.Tests.Appender.Internal;
using log4net.Layout;

using Xunit;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for <see cref="AnsiColorTerminalAppender"/>, which places the terminal reset codes
/// before any trailing line break so the colour ends with the text.
/// </summary>
public class AnsiColorTerminalAppenderTest
{
  /// <summary>Matches the appender's private PostEventCodes.</summary>
  private const string Reset = "\x1b[0m";

  /// <summary>The reset codes belong before the line break, whichever one it is.</summary>
  [Theory]
  [InlineData("", Reset)] // AnEmptyRender
  [InlineData("x", "x" + Reset)] // ASingleCharacter
  [InlineData("\n", Reset + "\n")] // NothingButALineFeed
  [InlineData("text", "text" + Reset)] // NoTrailingLineBreak
  [InlineData("\r", Reset + "\r")] // NothingButACarriageReturn
  [InlineData("text\n", "text" + Reset + "\n")] // TrailingLineFeed
  [InlineData("text\r", "text" + Reset + "\r")] // TrailingCarriageReturn
  [InlineData("text\r\n", "text" + Reset + "\r\n")] // TrailingCarriageReturnLineFeed
  [InlineData("text\n\r", "text" + Reset + "\n\r")] // TrailingLineFeedCarriageReturn
  [InlineData("text\n\n", "text\n" + Reset + "\n")] // TrailingDoubledLineFeedCountsAsOne
  public void TheResetCodesGoBeforeATrailingLineBreak(string message, string expected)
  {
    RecordingErrorHandler errorHandler = new();
    // Level.Info has no colour mapping configured, so nothing is prepended and the rendered
    // message is exactly what was logged, down to the empty string.
    AnsiColorTerminalAppender appender = new()
    {
      Layout = new PatternLayout("%message"),
      ErrorHandler = errorHandler
    };
    appender.ActivateOptions();

    TextWriter previous = Console.Out;
    using StringWriter captured = new();
    try
    {
      Console.SetOut(captured);
      // DoAppend is overloaded on LoggingEvent and LoggingEvent[], so this new cannot be short.
      appender.DoAppend(new LoggingEvent(new()
      {
        Level = Level.Info,
        Message = message,
        LoggerName = nameof(AnsiColorTerminalAppenderTest)
      }));
    }
    finally
    {
      Console.SetOut(previous);
    }

    // the event must not be dropped
    Assert.Empty(errorHandler.Messages);
    Assert.Equal(expected, captured.ToString());
  }

}
