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
using System.Reflection;

using System.Linq;

using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.Internal;

using Xunit;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for <see cref="LocalSyslogAppender"/>
/// </summary>
/// <remarks>
/// <para>
/// The appender itself writes through <c>syslog(3)</c>, whose output cannot be read back from a
/// test, so these tests cover the message preparation that happens before the native call.
/// </para>
/// </remarks>
public class LocalSyslogAppenderTest
{
  /// <summary>
  /// The message is marshaled to libc as a null-terminated string, so a NUL character in logged
  /// content would end the record there and drop everything the layout rendered after it.
  /// </summary>
  [Fact]
  public void NulCharactersAreEscaped()
    => Assert.Equal("priority=high\\0user=alice", EscapeNulCharacters("priority=high\0user=alice"));

  /// <summary>
  /// Several NUL characters must all be escaped, not just the first one.
  /// </summary>
  [Fact]
  public void EveryNulCharacterIsEscaped()
    => Assert.Equal("a\\0b\\0c", EscapeNulCharacters("a\0b\0c"));

  /// <summary>
  /// This escape is only about NUL. Newlines are <see cref="LocalSyslogAppender.NewLineHandling"/>.
  /// </summary>
  [Fact]
  public void MessagesWithoutNulCharactersAreUnchanged()
  {
    const string message = "System.InvalidOperationException: boom\r\n   at Program.Main()\tfield=1";

    Assert.Equal(message, EscapeNulCharacters(message));
  }

  /// <summary>
  /// An empty message takes the fast path, which must not turn it into anything else.
  /// </summary>
  [Fact]
  public void EmptyMessageIsUnchanged()
    => Assert.Empty(EscapeNulCharacters(string.Empty));

  /// <summary>
  /// <c>openlog</c> registers the identity for the process rather than for an appender, so the
  /// handle to it has to be shared instead of being kept per instance.
  /// </summary>
  [Fact]
  public void TheIdentityHandleBelongsToTheProcess()
  {
    FieldInfo field = typeof(LocalSyslogAppender).NonPublicField("_handleToIdentity");

    Assert.True(field.IsStatic);
  }

  /// <summary>
  /// Activating twice has to replace the registered identity rather than allocate another one and
  /// forget the first, which leaked a buffer per call.
  /// </summary>
  [PlatformFact(TestPlatforms.Linux)]
  public void ActivatingTwiceReplacesTheIdentity()
  {
    LocalSyslogAppender appender = new() { Identity = "log4net-test-first", Layout = new PatternLayout("%message") };
    appender.ActivateOptions();
    IntPtr first = CurrentIdentityHandle();

    appender.Identity = "log4net-test-second";
    appender.ActivateOptions();
    IntPtr second = CurrentIdentityHandle();

    Assert.NotEqual(IntPtr.Zero, first);
    Assert.NotEqual(IntPtr.Zero, second);
    Assert.NotEqual(first, second);
  }

  private static IntPtr CurrentIdentityHandle()
    => typeof(LocalSyslogAppender).GetFieldValue<IntPtr>("_handleToIdentity");

  /// <summary>
  /// A newline ends the record for a daemon that writes the message through to a line oriented
  /// log, so content could otherwise forge a second entry. glibc does not escape it.
  /// </summary>
  [Fact]
  public void NewLinesAreEscaped()
    => Assert.Equal("value\\r\\nJan  1 00:00:00 host sshd[1]: forged",
      EscapeNewLines("value\r\nJan  1 00:00:00 host sshd[1]: forged"));

  /// <summary>Both characters count, on their own as well as paired.</summary>
  [Theory]
  [InlineData("a\rb", "a\\rb")]
  [InlineData("a\nb", "a\\nb")]
  [InlineData("a\n\nb", "a\\n\\nb")]
  public void EveryNewLineIsEscaped(string message, string expected)
    => Assert.Equal(expected, EscapeNewLines(message));

  /// <summary>A message without newlines takes the fast path and comes through untouched.</summary>
  [Fact]
  public void MessagesWithoutNewLinesAreUnchanged()
    => Assert.Equal("field=1\tfield=2", EscapeNewLines("field=1\tfield=2"));

  /// <summary>Escaping is the default, because a daemon that splits the record is the common case.</summary>
  [Fact]
  public void NewLineHandlingDefaultsToEscape()
    => Assert.Equal(SyslogNewLineHandling.Escape,
      new LocalSyslogAppender().NewLineHandling);

  /// <summary>
  /// <c>newLineHandling</c> binds through <see cref="Enum.Parse(Type, string)"/>, which accepts any number, so an
  /// undefined value must not turn the escaping off unnoticed.
  /// </summary>
  [Theory]
  [InlineData(3)]
  [InlineData(5)]
  [InlineData(-1)]
  public void AnUndefinedNewLineHandlingIsRejected(int value)
  {
    LocalSyslogAppender appender = new() { NewLineHandling = (SyslogNewLineHandling)value };

    Assert.Throws<ArgumentOutOfRangeException>(appender.ActivateOptions);
  }

  /// <summary>Each defined value passes the check.</summary>
  [PlatformTheory(TestPlatforms.Linux)]
  [InlineData(SyslogNewLineHandling.Keep)]
  [InlineData(SyslogNewLineHandling.Split)]
  [InlineData(SyslogNewLineHandling.Escape)]
  public void EveryDefinedNewLineHandlingIsAccepted(SyslogNewLineHandling value)
  {
    LocalSyslogAppender appender = new()
    {
      NewLineHandling = value,
      Identity = "log4net-test",
      Layout = new PatternLayout("%message")
    };

    Assert.Null(Record.Exception(appender.ActivateOptions));
    appender.Close();
  }

  /// <summary>An undefined value set after activation escapes, as the default does.</summary>
  [Fact]
  public void AnUndefinedNewLineHandlingEscapes()
  {
    LocalSyslogAppender appender = new() { NewLineHandling = (SyslogNewLineHandling)5 };

    Assert.Equal(new[] { "a\\nb" }, GetRecords(appender, "a\nb"));
  }

  /// <summary><see cref="SyslogNewLineHandling.Keep"/> passes the newlines through.</summary>
  [Fact]
  public void KeepLeavesTheNewLines()
  {
    LocalSyslogAppender appender = new() { NewLineHandling = SyslogNewLineHandling.Keep };

    Assert.Equal(new[] { "a\nb" }, GetRecords(appender, "a\nb"));
  }

  /// <summary>
  /// A reader may break a line at these too, so <see cref="SyslogNewLineHandling.Escape"/> and
  /// <see cref="SyslogNewLineHandling.Split"/> escape them; <see cref="SyslogNewLineHandling.Keep"/> passes them.
  /// </summary>
  [Theory]
  [InlineData("a\vb", "a\\u000bb")] // VT
  [InlineData("a\fb", "a\\u000cb")] // FF
  [InlineData("a\u001cb", "a\\u001cb")] // FS
  [InlineData("a\u001db", "a\\u001db")] // GS
  [InlineData("a\u001eb", "a\\u001eb")] // RS
  [InlineData("a\u2028b", "a\\u2028b")] // LS
  [InlineData("a\u2029b", "a\\u2029b")] // PS
  [InlineData("a\u0085b", "a\\u0085b")] // NEL
  public void OtherLineBreaksAreEscapedUnlessKept(string message, string expected)
  {
    Assert.Equal(new[] { expected },
      GetRecords(new() { NewLineHandling = SyslogNewLineHandling.Escape }, message));
    Assert.Equal(new[] { expected },
      GetRecords(new() { NewLineHandling = SyslogNewLineHandling.Split }, message));
    Assert.Equal(new[] { message },
      GetRecords(new() { NewLineHandling = SyslogNewLineHandling.Keep }, message));
  }

  /// <summary><see cref="SyslogNewLineHandling.Split"/> escapes every line, not only the first.</summary>
  [Fact]
  public void SplitEscapesEveryLine()
    => Assert.Equal(new[] { "a\\u000bb", "c\\u2028d" },
      GetRecords(new() { NewLineHandling = SyslogNewLineHandling.Split }, "a\vb\nc\u2028d"));

  /// <summary>The escape comes before the cut, so the escaped record still fits the limit.</summary>
  [Fact]
  public void OtherLineBreaksAreEscapedBeforeTheCut()
  {
    LocalSyslogAppender appender = new() { MaxRecordSize = 512, ErrorHandler = new RecordingErrorHandler() };

    Assert.Equal(new[] { string.Concat(Enumerable.Repeat("\\u000b", 83)) + "...[truncated]" },
      GetRecords(appender, new string('\v', 100)));
  }

  /// <summary>Tab and text outside ASCII are no line breaks.</summary>
  [Fact]
  public void TabAndNonAsciiTextAreUnchanged()
    => Assert.Equal(new[] { "a\tb \u00e4\u3042" }, GetRecords(new(), "a\tb \u00e4\u3042"));

  /// <summary>One record per line, and a blank line is no record at all.</summary>
  [Fact]
  public void SplittingDropsTheEmptyLines()
    => Assert.Equal(new[] { "first", "second", "third" }, SplitLines("first\r\nsecond\n\nthird\r"));

  /// <summary>A render that is empty or only line breaks sends no record, on purpose.</summary>
  [Theory]
  [InlineData("")]
  [InlineData("\r\n\n")]
  public void SplittingNothingButLineBreaksGivesNoRecord(string message)
    => Assert.Empty(SplitLines(message));

  /// <summary>
  /// The record is the printf format string libc parses, so a percent sign in content would make
  /// the callee read an argument that was never passed.
  /// </summary>
  [Theory]
  [InlineData("%s", "%%s")]
  [InlineData("100%", "100%%")]
  [InlineData("%d%n", "%%d%%n")]
  [InlineData("rate=%s of %d", "rate=%%s of %%d")]
  public void EveryPercentSignIsEscaped(string message, string expected)
    => Assert.Equal(expected, EscapePercent(message));

  /// <summary>A message without a percent sign takes the fast path and comes through untouched.</summary>
  [Fact]
  public void MessagesWithoutPercentSignsAreUnchanged()
    => Assert.Equal("field=1 field=2", EscapePercent("field=1 field=2"));

  /// <summary>
  /// Only the two fixed parameters of the variadic libc function may be declared. A variadic
  /// argument travels differently from a fixed one on Apple arm64, where the callee then reads the
  /// wrong slot.
  /// </summary>
  [Fact]
  public void TheSyslogDeclarationPassesNoVariadicArgument()
  {
    MethodInfo syslog = typeof(LocalSyslogAppender).Assembly
      .NonPublicType("log4net.Util.NativeMethods")
      .NonPublicMethod("syslog");

    Assert.Equal(new[] { typeof(int), typeof(string) },
      syslog.GetParameters().Select(parameter => parameter.ParameterType));
  }

  /// <summary>
  /// Content that looks like a printf conversion reaches libc as the format string, so the
  /// escaping has to hold on the real call.
  /// </summary>
  [PlatformFact(TestPlatforms.Linux)]
  public void ContentThatLooksLikeAFormatStringIsLogged()
  {
    LocalSyslogAppender appender = new()
    {
      Identity = "log4net-test-format",
      Layout = new PatternLayout("%message")
    };
    appender.ActivateOptions();

    Assert.Null(Record.Exception(() => appender.DoAppend(new LoggingEvent(new LoggingEventData
    {
      Level = Level.Info,
      Message = "%s %n %x %99999$s",
      LoggerName = "FormatString"
    }))));
  }

  /// <summary>The default leaves room for glibc's prefix under the 212960 byte datagram.</summary>
  [Fact]
  public void MaxRecordSizeDefaultsTo204800()
    => Assert.Equal(204800, new LocalSyslogAppender().MaxRecordSize);

  /// <summary>Below 512 a record could not hold much more than the marker.</summary>
  [Theory]
  [InlineData(0)]
  [InlineData(511)]
  public void MaxRecordSizeRejectsValuesBelow512(int value)
    => Assert.Throws<ArgumentOutOfRangeException>(() => new LocalSyslogAppender().MaxRecordSize = value);

  /// <summary>A record of exactly the limit is sent as it is, and nothing is reported.</summary>
  [Fact]
  public void ARecordOfExactlyTheLimitIsUnchanged()
  {
    LocalSyslogAppender appender = new() { MaxRecordSize = 512, NewLineHandling = SyslogNewLineHandling.Keep };
    RecordingErrorHandler errorHandler = new();
    appender.ErrorHandler = errorHandler;

    Assert.Equal(new[] { new string('a', 512) }, GetRecords(appender, new string('a', 512)));
    Assert.Empty(errorHandler.Messages);
  }

  /// <summary>glibc drops a datagram over its send buffer silently: the record is cut and reported instead.</summary>
  [Fact]
  public void AnOversizeRecordIsCutAndReported()
  {
    LocalSyslogAppender appender = new() { MaxRecordSize = 512, NewLineHandling = SyslogNewLineHandling.Keep };
    RecordingErrorHandler errorHandler = new();
    appender.ErrorHandler = errorHandler;

    string[] records = GetRecords(appender, new string('a', 1000));

    Assert.Equal(new[] { new string('a', 498) + "...[truncated]" }, records);
    Assert.Single(errorHandler.Messages);
  }

  /// <summary>The limit counts UTF-8 bytes, and a cut keeps characters whole.</summary>
  [Fact]
  public void TheLimitCountsUtf8Bytes()
  {
    LocalSyslogAppender appender = new() { MaxRecordSize = 512, NewLineHandling = SyslogNewLineHandling.Keep };
    appender.ErrorHandler = new RecordingErrorHandler();

    Assert.Equal(new[] { new string('\u3042', 166) + "...[truncated]" },
      GetRecords(appender, new string('\u3042', 500)));
  }

  /// <summary>
  /// The cut comes before the percent signs are doubled: glibc folds them back, and a cut after
  /// doubling could leave a lone percent sign.
  /// </summary>
  [Fact]
  public void PercentSignsAreCountedOnce()
  {
    LocalSyslogAppender appender = new() { MaxRecordSize = 512, NewLineHandling = SyslogNewLineHandling.Keep };
    appender.ErrorHandler = new RecordingErrorHandler();

    Assert.Equal(new[] { new string('%', 498) + "...[truncated]" }, GetRecords(appender, new string('%', 1000)));
  }

  /// <summary>Escaped newlines are longer than the newlines, so the escape comes before the cut.</summary>
  [Fact]
  public void EscapedNewLinesCountAgainstTheLimit()
  {
    LocalSyslogAppender appender = new() { MaxRecordSize = 512, NewLineHandling = SyslogNewLineHandling.Escape };
    appender.ErrorHandler = new RecordingErrorHandler();

    string expected = string.Concat(Enumerable.Repeat("\\n", 249)) + "...[truncated]";
    Assert.Equal(new[] { expected }, GetRecords(appender, new string('\n', 300)));
  }

  /// <summary>In split mode the limit applies to each line on its own.</summary>
  [Fact]
  public void SplitModeCutsEachLine()
  {
    LocalSyslogAppender appender = new() { MaxRecordSize = 512, NewLineHandling = SyslogNewLineHandling.Split };
    RecordingErrorHandler errorHandler = new();
    appender.ErrorHandler = errorHandler;

    string[] records = GetRecords(appender, "short\n" + new string('a', 1000));

    Assert.Equal(new[] { "short", new string('a', 498) + "...[truncated]" }, records);
    Assert.Single(errorHandler.Messages);
  }

  private static string[] GetRecords(LocalSyslogAppender appender, string message)
    => appender.Invoke<string[]>(nameof(GetRecords), [message]);

  private static string EscapePercent(string message)
    => typeof(LocalSyslogAppender).Invoke<string>(nameof(EscapePercent), [message]);

  private static string EscapeNewLines(string message)
    => typeof(LocalSyslogAppender).Invoke<string>(nameof(EscapeNewLines), [message]);

  private static string[] SplitLines(string message)
    => typeof(LocalSyslogAppender).Invoke<string[]>(nameof(SplitLines), [message]);

  private static string EscapeNulCharacters(string message)
    => typeof(LocalSyslogAppender).Assembly
      .NonPublicType("log4net.Appender.Internal.ContentEscape")
      .Invoke<string>(nameof(EscapeNulCharacters), [message]);
}
