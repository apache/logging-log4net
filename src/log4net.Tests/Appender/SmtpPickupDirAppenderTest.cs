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
using System.Linq;
using System.Text;

using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Tests.Appender.Internal;

using Xunit;

using PeanutButter.Utils;

namespace log4net.Tests.Appender;

/// <summary>
/// Used for internal unit testing the <see cref="SmtpPickupDirAppender"/> class.
/// </summary>
public sealed class SmtpPickupDirAppenderTest : IDisposable
{

  private sealed class SilentErrorHandler : IErrorHandler
  {
    private readonly StringBuilder _buffer = new();

    public string Message => _buffer.ToString();

    public void Error(string message) => _buffer.Append(message + '\n');

    public void Error(string message, Exception e) => _buffer.Append(message + '\n' + e.Message + '\n');

    public void Error(string message, Exception? e, ErrorCode errorCode)
      => _buffer.Append(message + '\n' + e?.Message + '\n');
  }


  /// <summary>
  /// Shuts down any loggers in the hierarchy, along
  /// with all appenders, and deletes any test files used
  /// for logging.
  /// </summary>
  private static void ResetLogger()
  {
    // Regular users should not use the clear method lightly!
    LogManager.GetRepository().ResetConfiguration();
    LogManager.GetRepository().Shutdown();
    ((Repository.Hierarchy.Hierarchy)LogManager.GetRepository()).Clear();
  }

  /// <summary>
  /// Any initialization that happens before each test can
  /// go here
  /// </summary>
  public SmtpPickupDirAppenderTest() => ResetLogger();

  /// <summary>
  /// Any steps that happen after each test go here
  /// </summary>
  public void Dispose() => ResetLogger();

  /// <summary>
  /// Creates a logger hierarchy, configures a SMTP pickup dir appender and returns an ILogger
  /// </summary>
  /// <param name="appender">The appender to use</param>
  /// <param name="layout">The layout, <c>%m%n</c> when <see langword="null"/>.</param>
  /// <returns>A configured ILogger</returns>
  private static ILogger CreateLogger(SmtpPickupDirAppender appender, PatternLayout? layout = null)
  {
    Repository.Hierarchy.Hierarchy h = (Repository.Hierarchy.Hierarchy)LogManager.CreateRepository("TestRepository");

    layout ??= new PatternLayout { ConversionPattern = "%m%n" };
    layout.ActivateOptions();

    appender.Layout = layout;
    appender.ActivateOptions();

    h.Root.AddAppender(appender);
    h.Configured = true;

    ILogger log = h.GetLogger("Logger");
    return log;
  }

  /// <summary>
  /// Create an appender to use for the logger
  /// </summary>
  /// <param name="pickupDir">The directory the appender writes its mails to.</param>
  /// <param name="handler">The error handler to use.</param>
  /// <returns></returns>
  private static SmtpPickupDirAppender CreateSmtpPickupDirAppender(string pickupDir, IErrorHandler handler)
    => new()
    {
      PickupDir = pickupDir,
      ErrorHandler = handler
    };

  /// <summary>
  /// Destroys the logger hierarchy created by <see cref="SmtpPickupDirAppenderTest.CreateLogger"/>
  /// </summary>
  private static void DestroyLogger()
  {
    Repository.Hierarchy.Hierarchy h = (Repository.Hierarchy.Hierarchy)LogManager.GetRepository("TestRepository");
    h.ResetConfiguration();
    //Replace the repository selector so that we can recreate the hierarchy with the same name if necessary
    LoggerManager.RepositorySelector = new DefaultRepositorySelector(typeof(log4net.Repository.Hierarchy.Hierarchy));
  }

  /// <summary>
  /// An unpaired surrogate used to abort the write, losing every buffered event with it and
  /// leaving a truncated mail behind for the pickup service to send.
  /// </summary>
  [Fact]
  public void ContentThatCannotBeEncodedDoesNotDestroyTheBatch()
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    ILogger log = CreateLogger(appender);

    log.Log(GetType(), Level.Info, "poison" + (char)0xd800 + "event", null);
    log.Log(GetType(), Level.Info, "the event after it", null);
    DestroyLogger();

    Assert.Single(Directory.GetFiles(pickupDir.Path));
    string content = File.ReadAllText(Directory.GetFiles(pickupDir.Path)[0]);

    Assert.Contains(@"poison\ud800event", content, StringComparison.Ordinal);
    Assert.Contains("the event after it", content, StringComparison.Ordinal);
    // Unexpected error message
    Assert.Equal(string.Empty, sh.Message);
  }

  /// <summary>
  /// An event that fails to render is replaced by a marker; the mail still carries the others.
  /// </summary>
  [Fact]
  public void EventThatFailsToRenderBecomesAMarkerInTheMail()
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    appender.Layout = new ThrowingLayout();
    appender.ActivateOptions();

    foreach (string message in new[] { "a", ThrowingLayout.FailingMessage, "c" })
    {
      appender.DoAppend(new LoggingEvent(GetType(), null, "test", Level.Info, message, null));
    }
    appender.Close();

    string content = File.ReadAllText(Directory.GetFiles(pickupDir.Path)[0]);
    Assert.Contains(
      "a\n<log4net.Error>Exception rendering event</log4net.Error>" + Environment.NewLine + "c\n", content, StringComparison.Ordinal);
    Assert.NotEmpty(sh.Message);
  }

  /// <summary>
  /// A resize together with a new <see cref="SmtpPickupDirAppender.PickupDir"/> sends the old buffer
  /// into the new folder, after its path was trimmed and made absolute.
  /// </summary>
  [Fact]
  public void AResizeSendsTheOldBufferToTheNewConvertedPickupDir()
  {
    using AutoTempFolder oldDir = new();
    using AutoTempFolder newDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(oldDir.Path, sh);
    appender.Layout = new PatternLayout("%m%n");
    appender.BufferSize = 5;
    appender.ActivateOptions();
    foreach (string message in new[] { "1", "2", "3" })
    {
      appender.DoAppend(new LoggingEvent(GetType(), null, "test", Level.Info, message, null));
    }

    appender.PickupDir = "  " + newDir.Path + "  ";
    appender.BufferSize = 2;
    appender.ActivateOptions();

    // Unexpected error message
    Assert.Empty(sh.Message);
    Assert.Empty(Directory.GetFiles(oldDir.Path));
    Assert.Contains("1" + Environment.NewLine + "2" + Environment.NewLine + "3" + Environment.NewLine,
      File.ReadAllText(Directory.GetFiles(newDir.Path).Single()), StringComparison.Ordinal);
  }

  /// <summary>
  /// SMTP allows a CR only before LF, and Sendmail defers a picked up mail with a lone one. Such a CR
  /// from content is written as <c>\r</c>; a CRLF stays a line end.
  /// </summary>
  [Fact]
  public void ALoneCarriageReturnIsEscaped()
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    ILogger log = CreateLogger(appender);

    log.Log(GetType(), Level.Info, "mallory\rx", null);
    log.Log(GetType(), Level.Info, "first line\r\nsecond line", null);
    DestroyLogger();

    string file = Directory.GetFiles(pickupDir.Path)[0];
    string content = File.ReadAllText(file);
    Assert.Contains("mallory\\rx", content, StringComparison.Ordinal);
    Assert.Contains("first line\r\nsecond line", content, StringComparison.Ordinal);
    byte[] bytes = File.ReadAllBytes(file);
    bool bareCarriageReturn = false;
    for (int i = 0; i < bytes.Length; i++)
    {
      bareCarriageReturn |= bytes[i] == '\r' && (i + 1 == bytes.Length || bytes[i + 1] != '\n');
    }
    Assert.False(bareCarriageReturn, "a CR without LF in the file");
    // Unexpected error message
    Assert.Equal(string.Empty, sh.Message);
  }

  /// <summary>
  /// The appender used to close the file with a lone dot, so a logged line that is only a dot was
  /// indistinguishable from it and ended the mail early for an agent honouring the terminator.
  /// </summary>
  [Fact]
  public void ALoggedDotIsTheOnlyDotLineInTheFile()
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    ILogger log = CreateLogger(appender);

    log.Log(GetType(), Level.Info, ".", null);
    log.Log(GetType(), Level.Info, "the event after it", null);
    DestroyLogger();

    string[] lines = File.ReadAllLines(Directory.GetFiles(pickupDir.Path)[0]);

    Assert.Single(Array.FindAll(lines, line => line == "."));
    Assert.Contains("the event after it", lines);
    // Unexpected error message
    Assert.Equal(string.Empty, sh.Message);
  }

  /// <summary>
  /// Tests if the sent message contained the date header.
  /// </summary>
  [Fact]
  public void TestOutputContainsSentDate()
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    ILogger log = CreateLogger(appender);
    DateTime beforeLog = DateTime.UtcNow;
    log.Log(GetType(), Level.Info, "This is a message", null);
    log.Log(GetType(), Level.Info, "This is a message 2", null);
    DestroyLogger();

    Assert.Single(Directory.GetFiles(pickupDir.Path));
    string[] fileContent = File.ReadAllLines((Directory.GetFiles(pickupDir.Path)[0]));
    bool hasDateHeader = false;
    const string dateHeaderStart = "Date: ";
    foreach (string line in fileContent)
    {
      if (line.StartsWith(dateHeaderStart))
      {
        string datePart = line.Substring(dateHeaderStart.Length);
        DateTime date = DateTime.ParseExact(datePart, "r", System.Globalization.CultureInfo.InvariantCulture);
        double diff = Math.Abs((date - beforeLog).TotalMilliseconds);
        Assert.True(diff <= 5000, "Times should be equal, allowing a diff of five seconds to make test robust");
        hasDateHeader = true;
      }
    }
    Assert.True(hasDateHeader, "Output must contains a date header");

    // Unexpected error message
    Assert.Equal(string.Empty, sh.Message);
  }

  /// <summary>
  /// Verifies that file extension is applied to output file name.
  /// </summary>
  [Fact]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1846:Prefer 'AsSpan' over 'Substring'",
    Justification = "only .net8")]
  public void TestConfigurableFileExtension()
  {
    const string fileExtension = "eml";
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    appender.FileExtension = fileExtension;
    ILogger log = CreateLogger(appender);
    log.Log(GetType(), Level.Info, "This is a message", null);
    log.Log(GetType(), Level.Info, "This is a message 2", null);
    DestroyLogger();

    Assert.Single(Directory.GetFiles(pickupDir.Path));
    FileInfo fileInfo = new(Directory.GetFiles(pickupDir.Path)[0]);
    Assert.Equal("." + fileExtension, fileInfo.Extension);
    Assert.True(Guid.TryParse(fileInfo.Name.Substring(0, fileInfo.Name.Length - fileInfo.Extension.Length), out _));

    // Unexpected error message
    Assert.Equal("", sh.Message);
  }

  /// <summary>
  /// Verifies that logging a message actually produces output
  /// </summary>
  [Fact]
  public void TestDefaultFileNameIsAGuid()
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    ILogger log = CreateLogger(appender);
    log.Log(GetType(), Level.Info, "This is a message", null);
    log.Log(GetType(), Level.Info, "This is a message 2", null);
    DestroyLogger();

    Assert.Single(Directory.GetFiles(pickupDir.Path));
    FileInfo fileInfo = new(Directory.GetFiles(pickupDir.Path)[0]);
    Assert.Empty(fileInfo.Extension);
    Assert.True(Guid.TryParse(fileInfo.Name, out _));

    // Unexpected error message
    Assert.Equal(string.Empty, sh.Message);
  }

  /// <summary>
  /// A short ASCII body goes out as 8bit, unchanged.
  /// </summary>
  [Fact]
  public void AShortAsciiBodyIsEightBit()
  {
    Mail mail = LogAndRead(null, "This is a message");

    AssertMimeHeaders(mail, "8bit");
    Assert.Equal("This is a message" + NewLine + NewLine, mail.Body);
  }

  /// <summary>
  /// Without a charset a reader takes the body as US-ASCII and garbles non-ASCII text.
  /// </summary>
  [Fact]
  public void CyrillicTextIsDeclaredAsUtf8()
  {
    Mail mail = LogAndRead(null, "Привет");

    AssertMimeHeaders(mail, "8bit");
    Assert.Equal("Привет" + NewLine + NewLine, mail.Body);
  }

  /// <summary>
  /// A line over 998 octets gets the mail refused by a strict server, so the body goes out as base64,
  /// with multi-byte characters across the 57-octet cuts.
  /// </summary>
  [Fact]
  public void ALongNonAsciiLineIsBase64()
  {
    string message = "a" + string.Concat(Enumerable.Repeat("€", 300)) + string.Concat(Enumerable.Repeat("\U0001F600", 50));

    Mail mail = LogAndRead(null, message);

    AssertMimeHeaders(mail, "base64");
    Assert.Equal(message + NewLine + NewLine, DecodeBase64(mail.Body));
  }

  /// <summary>
  /// Two events without a line break between them exceed the limit only together.
  /// </summary>
  [Fact]
  public void EventsJoinedIntoOneLongLineAreBase64()
  {
    Mail mail = LogAndRead(new PatternLayout("%m"), new string('a', 600), new string('b', 600));

    AssertMimeHeaders(mail, "base64");
    Assert.Equal(new string('a', 600) + new string('b', 600) + NewLine, DecodeBase64(mail.Body));
  }

  /// <summary>
  /// A full last base64 line is not followed by an empty one, and a partial one is padded.
  /// </summary>
  [Theory]
  [InlineData(1, 4)]
  [InlineData(0, 76)]
  public void TheLastBase64LineIsNeitherEmptyNorUnpadded(int extraOctets, int lastLineLength)
  {
    // 1140 octets are 20 lines of 57; the two line breaks after the message count too.
    string message = new('a', 1140 + extraOctets - 2 * NewLine.Length);

    Mail mail = LogAndRead(null, message);

    AssertMimeHeaders(mail, "base64");
    Assert.Equal(message + NewLine + NewLine, DecodeBase64(mail.Body));
    string[] lines = mail.Body.Split([NewLine], StringSplitOptions.None);
    Assert.Equal(lastLineLength, lines[lines.Length - 2].Length);
  }

  /// <summary>
  /// In base64 the layout header and footer are encoded with the events.
  /// </summary>
  [Fact]
  public void HeaderAndFooterAreInsideTheBase64Body()
  {
    PatternLayout layout = new("%m%n") { Header = "HEADER" + NewLine, Footer = "FOOTER" + NewLine };

    Mail mail = LogAndRead(layout, new string('a', 1000));

    AssertMimeHeaders(mail, "base64");
    Assert.Equal("HEADER" + NewLine + new string('a', 1000) + NewLine + "FOOTER" + NewLine + NewLine,
      DecodeBase64(mail.Body));
  }

  /// <summary>
  /// A NUL from the layout header is not escaped, so the body goes out as base64.
  /// </summary>
  [Fact]
  public void ANulInTheLayoutHeaderIsBase64()
  {
    PatternLayout layout = new("%m%n") { Header = "head\0er" + NewLine };

    Mail mail = LogAndRead(layout, "x");

    AssertMimeHeaders(mail, "base64");
    Assert.Equal("head\0er" + NewLine + "x" + NewLine + NewLine, DecodeBase64(mail.Body));
    Assert.DoesNotContain((byte)0, mail.Bytes);
  }

  /// <summary>
  /// A NUL from content is escaped as <c>\0</c>, as the other sinks do, and the body stays 8bit.
  /// </summary>
  [Fact]
  public void ANulInAMessageIsEscaped()
  {
    Mail mail = LogAndRead(null, "a\0b");

    AssertMimeHeaders(mail, "8bit");
    Assert.Equal(@"a\0b" + NewLine + NewLine, mail.Body);
    Assert.DoesNotContain((byte)0, mail.Bytes);
  }

  /// <summary>
  /// An escaped lone CR does not change the transfer encoding.
  /// </summary>
  [Fact]
  public void AnEscapedCarriageReturnStaysEightBit()
  {
    Mail mail = LogAndRead(null, "x\ry");

    AssertMimeHeaders(mail, "8bit");
    Assert.Equal(@"x\ry" + NewLine + NewLine, mail.Body);
  }

  /// <summary>
  /// A server refuses an oversize mail as a whole, so a batch over the budget becomes several files.
  /// </summary>
  [Fact]
  public void ABatchOverTheBudgetIsWrittenAsSeveralMails()
  {
    string[] bodies = LogAndReadBodies(out string errors, 4096, null,
      new string('a', 1500), new string('b', 1500), new string('c', 1500), new string('d', 1500));

    Assert.Empty(errors);
    Assert.Equal(new[]
    {
      new string('a', 1500) + NewLine + new string('b', 1500) + NewLine + NewLine,
      new string('c', 1500) + NewLine + new string('d', 1500) + NewLine + NewLine,
    }, bodies);
  }

  /// <summary>A record too long for one mail is cut, marked and reported.</summary>
  [Fact]
  public void ARecordOverTheBudgetIsCutAndReported()
  {
    string[] bodies = LogAndReadBodies(out string errors, 4096, new PatternLayout("%m"), new string('a', 5000));

    Assert.Equal(new[] { new string('a', 4082 - NewLine.Length) + "...[truncated]" + NewLine }, bodies);
    Assert.Equal("Truncated 1 logging event(s) to fit a mail body of 4096 bytes.\n", errors);
  }

  /// <summary>
  /// A cut can part CR from LF. The lone CR then goes out in base64, where a strict server accepts it.
  /// </summary>
  [Fact]
  public void ACutBetweenCarriageReturnAndLineFeedIsBase64()
  {
    // Eight full lines, then a line whose CR is the last character that fits before the marker.
    string message = string.Concat(Enumerable.Repeat(new string('a', 500) + "\r\n", 8))
      + new string('a', 65 - NewLine.Length) + "\r\n" + new string('b', 100);
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    appender.MaxBodySize = 4096;
    ILogger log = CreateLogger(appender, new PatternLayout("%m"));

    log.Log(GetType(), Level.Info, message, null);
    DestroyLogger();

    Mail mail = Read(Directory.GetFiles(pickupDir.Path).Single());
    AssertMimeHeaders(mail, "base64");
    Assert.EndsWith("a\r...[truncated]" + NewLine, DecodeBase64(mail.Body), StringComparison.Ordinal);
  }

  /// <summary>Header and footer that fill the budget leave every event as the marker alone: reported once.</summary>
  [Fact]
  public void HeaderAndFooterOverTheBudgetAreReported()
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    appender.MaxBodySize = 4096;
    appender.Layout = new PatternLayout("%m%n") { Header = new string('h', 4082 - NewLine.Length) };

    appender.ActivateOptions();

    Assert.StartsWith("Header and footer leave no room in a mail body of 4096 bytes", sh.Message, StringComparison.Ordinal);
  }

  /// <summary>The default is that of the other mail appenders.</summary>
  [Fact]
  public void MaxBodySizeDefaultsTo1MiB()
    => Assert.Equal(1_048_576, new SmtpPickupDirAppender().MaxBodySize);

  /// <summary>A budget below the smallest useful mail is refused.</summary>
  [Fact]
  public void MaxBodySizeRejectsValuesBelowTheMinimum()
    => Assert.Throws<ArgumentOutOfRangeException>(() => new SmtpPickupDirAppender { MaxBodySize = 4095 });

  /// <summary>One mail that cannot be written is reported and does not cost the rest of the batch.</summary>
  [Fact]
  public void AFailedMailDoesNotCostTheRestOfTheBatch()
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    appender.MaxBodySize = 4096;
    // Call 1 is ActivateOptions, call 2 opens the first mail.
    appender.SecurityContext = new FailsOnCall(2);
    ILogger log = CreateLogger(appender);

    foreach (char c in "abcd")
    {
      log.Log(GetType(), Level.Info, new string(c, 1500), null);
    }
    DestroyLogger();

    Mail mail = Read(Directory.GetFiles(pickupDir.Path).Single());
    // Lines of 1500 characters go out as base64.
    Assert.Equal(new string('c', 1500) + NewLine + new string('d', 1500) + NewLine + NewLine, DecodeBase64(mail.Body));
    Assert.Equal($"Failed to write a mail to the pickup directory [{appender.PickupDir}].\nno access\n",
      sh.Message);
  }

  /// <summary>A security context whose n-th impersonation fails.</summary>
  private sealed class FailsOnCall(int call) : SecurityContext
  {
    private int _calls;

    /// <inheritdoc/>
    public override IDisposable? Impersonate(object state)
      => ++_calls == call ? throw new UnauthorizedAccessException("no access") : null;
  }

  private static string NewLine => Environment.NewLine;

  /// <summary>
  /// Logs the messages with the given budget and reads back the decoded bodies of all mails, sorted.
  /// </summary>
  private static string[] LogAndReadBodies(out string errors, int maxBodySize, PatternLayout? layout, params string[] messages)
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    SmtpPickupDirAppender appender = CreateSmtpPickupDirAppender(pickupDir.Path, sh);
    appender.MaxBodySize = maxBodySize;
    ILogger log = CreateLogger(appender, layout);
    foreach (string message in messages)
    {
      log.Log(typeof(SmtpPickupDirAppenderTest), Level.Info, message, null);
    }
    DestroyLogger();

    errors = sh.Message;
    string[] bodies = Directory.GetFiles(pickupDir.Path).Select(Read)
      .Select(mail => mail.Headers.Contains("Content-Transfer-Encoding: base64") ? DecodeBase64(mail.Body) : mail.Body)
      .ToArray();
    Array.Sort(bodies, StringComparer.Ordinal);
    return bodies;
  }

  /// <summary>Reads one mail file.</summary>
  private static Mail Read(string file)
  {
    byte[] bytes = File.ReadAllBytes(file);
    string content = new UTF8Encoding(false, true).GetString(bytes);
    int end = content.IndexOf(NewLine + NewLine, StringComparison.Ordinal);
    Assert.True(end > 0, "no blank line after the headers");
    return new(content.Substring(0, end).Split([NewLine], StringSplitOptions.None),
      content.Substring(end + 2 * NewLine.Length), bytes);
  }

  /// <summary>
  /// Logs the messages through a new pickup appender and reads back the one mail it wrote.
  /// </summary>
  private static Mail LogAndRead(PatternLayout? layout, params string[] messages)
  {
    using AutoTempFolder pickupDir = new();
    SilentErrorHandler sh = new();
    ILogger log = CreateLogger(CreateSmtpPickupDirAppender(pickupDir.Path, sh), layout);
    foreach (string message in messages)
    {
      log.Log(typeof(SmtpPickupDirAppenderTest), Level.Info, message, null);
    }
    DestroyLogger();

    // Unexpected error message
    Assert.Empty(sh.Message);
    return Read(Directory.GetFiles(pickupDir.Path).Single());
  }

  /// <summary>
  /// Asserts the seven headers, the MIME ones among them, with exactly one transfer encoding.
  /// </summary>
  private static void AssertMimeHeaders(Mail mail, string transferEncoding)
  {
    Assert.Equal(7, mail.Headers.Length);
    Assert.Contains("MIME-Version: 1.0", mail.Headers);
    Assert.Contains("Content-Type: text/plain; charset=utf-8", mail.Headers);
    Assert.Equal(new[] { "Content-Transfer-Encoding: " + transferEncoding },
      mail.Headers.Where(header => header.StartsWith("Content-Transfer-Encoding:", StringComparison.Ordinal)));
  }

  /// <summary>
  /// Checks the line lengths of a base64 body and decodes it as UTF-8.
  /// </summary>
  private static string DecodeBase64(string body)
  {
    string[] lines = body.Split([NewLine], StringSplitOptions.None);
    // the body ends with a line break
    Assert.Empty(lines[lines.Length - 1]);
    for (int i = 0; i < lines.Length - 1; i++)
    {
      Assert.True(i < lines.Length - 2 ? lines[i].Length == 76 : lines[i].Length is >= 1 and <= 76,
        $"line {i} has {lines[i].Length} characters");
    }
    return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(string.Concat(lines)));
  }

  /// <summary>One mail file: its header lines, the body after the blank line, and its bytes.</summary>
  private readonly record struct Mail(string[] Headers, string Body, byte[] Bytes);
}