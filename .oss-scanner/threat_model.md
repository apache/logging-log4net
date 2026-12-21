# Threat model: Apache log4net

## Read first

- `SECURITY.md` and `AGENTS.md` at the repository root (`/src`). `SECURITY.md` decides what is in
  scope and what is a vulnerability; `AGENTS.md` gives the code style and test conventions.
- The audit is offline. Where `SECURITY.md` says to fetch a document, read the copy taken when the
  image was built: `/opt/logging-security/_threat-model-common.adoc` (the threat model),
  `faq.adoc` (frequently reported non-issues) and `vdr.xml` (previously disclosed vulnerabilities).
- `SECURITY.md` addresses an agent working with a researcher. Read "inform the researcher" as
  "say so in the report".

The two rules most often got wrong: **configuration is trusted**, including the types, members and
converters it names, so a finding that needs control of it is out of scope. **Content is untrusted**
(messages, rendered parameters, exception text, context property values): it must never be
rejected, only escaped where the output format requires it; structural identifiers (logger names,
the syslog identity), by contrast, are trusted, and rejecting a malformed one is correct where
silently altering it is not.

## Components that matter most / least

Matters most:

- **Structured output** must stay well-formed whatever the content, except an event cut at a size
  limit (see below): `XmlLayout`, `XmlLayoutSchemaLog4j`, and the RFC 3164 framing built by
  `RemoteSyslogAppender`. A content character that breaks the structure of the document log4net
  itself emits is a defect we own (log injection, CWE-117).
- `LocalSyslogAppender` builds no framing; libc `syslog()` does. Content passed to it must not act
  as a format string (`EscapePercent`).
- `log4net.Appender.Internal.ContentEscape` and `RemoteSyslogAppender.AppendMessage`: the shared
  escapes are `\0` for NUL, `\r` and `\n`, and `\uXXXX` for anything else. A sink that cannot carry a
  character escapes it visibly; it never drops the character, the rest of the record, or the event,
  except as noted under severity and for the encodings that are not supported (below).
  `AppenderSkeleton.RenderLoggingEvent` escapes lone surrogates for every appender, so a sink needs no
  call of its own for them. `LogLog` escapes lone surrogates in the text that it writes to the console
  and to `Trace`. NUL stays per sink.
- Anything where untrusted content reaches pattern converters, format expansion, or the appenders
  that send it on: `UdpAppender`, `RemoteSyslogAppender`, `TelnetAppender`, and the mail appenders,
  `SmtpAppender` and `SmtpPickupDirAppender` in core and `SmtpAppender` in `log4net.Ext.Mail`.
- `TelnetAppender` is the only inbound network surface: it listens and streams events to whoever
  connects. Its listening address and port are configuration (trusted), but its handling of
  connections is in scope, except as noted below.
- Robustness: an appender must never let an exception escape to the logging caller, and must not
  hang, crash the process or leak resources because of content.

Less important or out of scope:

- `src/log4net.Tests`, `src/log4net.Tests.Aot`, `src/log4net.Ext.Mail.Tests`, `src/integration-testing`,
  `examples/`, `scripts/`, the site under `src/site`: tooling and tests, not shipped code.
- `PatternLayout` and other unstructured layouts make **no** injection guarantee: CR/LF in the output
  of a plain-text layout is by design (FAQ, CWE-93).
- A logged object's own `ToString()` is application code: one that recurses or never terminates is
  not a log4net defect. One that throws is caught while rendering (`RendererMap.FindAndRender`); a
  path where that exception still reaches the logging caller is in scope.
- `DefaultRenderer` writes each nested collection in full, at each place where it occurs. It has no
  limit for depth or size. A deep object graph, such as a parsed `XmlDocument`, or a collection that
  contains itself can overflow the stack.
  Collections that share their children can make the output grow exponentially. The application must
  limit the object graphs that it logs. Not a finding (common threat model, objects passed to a log
  statement).
- A handler of `LogLog.LogReceived` is application code. log4net reports its exception and calls the
  next handler; a path where that exception still reaches the logging caller is in scope.
- The character set in the mail header tells a reader how to decode the body. Only `utf-16` and `utf-32`
  leave the byte order open, and log4net writes a byte order mark for them. A reader that follows a byte
  order mark against the character set in the header is not a finding.
- An encoding that cannot write a backslash (for example `x-IA5-German`, `IBM420`) is not supported.
  log4net writes `?` for a character that such an encoding cannot write. XML layouts are not supported
  with it.
- ISO-2022 encodings (code pages 50220, 50221, 50222, 50225) are not supported. An ESC, SO or SI
  character in content changes the character set of the text after it. The deprecated
  `log4net.Appender.SmtpAppender` loses the text after such a character. Code page 50220 writes
  halfwidth katakana as fullwidth katakana.
- The deprecated `log4net.Appender.SmtpAppender` gives a different character set in the mail header
  than the body uses for code page 932 (`iso-2022-jp` for `shift_jis`) and code pages 1250 to 1254.
- An event that is larger than the size limit of a sink is cut and marked. With an XML layout the cut
  event is not well-formed. log4net closes an open CDATA section, so the cut event cannot hide the
  events after it. Not a finding.
- The musl C library cuts a `syslog(3)` record at 1024 bytes. This is a limit of the platform.
  `MaxRecordSize` 957 lets log4net cut and mark the record. Documented. Not a finding.
- `TraceAppender` and `DebugAppender` give the text to the trace listeners. A listener owns its sink.
  An event that the default listener loses or cuts in `syslog(3)` is documented. Not a finding.
- In `Split` mode the enqueue wait of `RemoteSyslogAppender` applies to each line, so an event with
  many lines can wait longer than `EnqueueTimeoutMillis` in total. Documented. Not a finding.
- Clients of `TelnetAppender` are trusted (administrators, developers). A client that reads slowly
  slows the logging calls. Documented. Not a finding.
- `RemoteSyslogAppender` sends a record again one time after a socket error. A burst of ICMP errors
  can lose more records. UDP gives no delivery guarantee, and `maxDatagramSize` prevents the errors.
  Documented. Not a finding.
- `%aspnet-request` shows form fields only after the application has read the whole body with
  `GetBufferedInputStream`. Most applications read the body in a different way: `Request.Form` and
  `Request.InputStream` (MVC, WebForms) or `GetBufferlessInputStream`. For them, `%aspnet-request`
  shows no form fields. The layout never reads the body from the client. Documented. Not a finding.
- If a request has more names than `aspnet:MaxHttpCollectionKeys` allows, System.Web throws for the
  first reader only. If `%aspnet-request` is that reader, it shows `NOT AVAILABLE` for that event
  (query string, cookies) or no form field, and the application then gets a cut collection and no
  exception. The limit is off by default. Not a finding.
- Without a key, `%aspnet-request` and `%aspnet-session` show the names only, not the values.
  Documented. Not a finding.
- Outside Windows the default `ExclusiveLock` of `FileAppender` keeps no second writer out. Two writers
  to one file overwrite the text of each other. Which writers use a file is configuration. Documented.
  Not a finding.
- A write to the log file that fails (full volume, I/O error) can get an event, or a part of it, into
  the file later. With `InterProcessLock` that part can replace records that another process wrote in
  the meantime. The cause is the volume, not the content of one event. Documented. Not a finding.
- If another program has a numbered backup open, `RollingFileAppender` cannot rename it when the date
  changes. The backup then counts in the new period. The appender deletes it when that period reaches
  `MaxSizeRollBackups`. The cause is the other program, not content. Not a finding.
- A log file that is truncated in place (for example logrotate `copytruncate`) stops an appender with
  `InterProcessLock` until the file is as long as it was at the open. With the default lock and with
  `NoLock` the file then starts with NUL characters. Documented. Not a finding.
- Redaction of configuration messages works by parameter name and by connection string keyword.
  A secret under another name, or in a connection string that is not well-formed, can show. Not a finding.

## How to exercise it

- The image is built and restored, so the tests run offline:
  `dotnet test src/log4net.Tests/log4net.Tests.csproj --no-build --filter <Name>`.
- `src/log4net.Tests/Layout/XmlLayoutTest.cs` and `src/log4net.Tests/Appender/RemoteSyslogAppenderTest.cs`
  show how to drive a layout or appender in memory. A good reproducer is a single NUnit test that
  logs crafted content and asserts on the formatted output.

## How you rate severity

Name the adversary first, then check that capability against the threat model. If it needs a
capability the model does not grant, it is not a vulnerability: call it a correctness bug, a
reliability defect or hardening, and say so. That is more useful to us than a severity.

- **Critical**: code execution, or reading/writing arbitrary files, driven by untrusted content alone.
- **High**: untrusted content that breaks the structure of XML or RFC 3164 syslog output, so that it
  forges or hides records for a parser that consumes the document as log4net emitted it; or that
  crashes the host process through log4net's own code (an unhandled exception on a background
  thread, a stack overflow from recursion driven by content).
- **Medium**: denial of service from content within normal size limits (unbounded memory, CPU, or a
  hang of the logging call), or an event or part of a record silently lost because of its content.
  Not a finding: `RemoteSyslogAppender` for an empty render, and `LocalSyslogAppender` in `Split`
  mode for a render that is empty or only CR and LF, send no record. No text is lost.
- **Low**: resource leaks, missing escapes with no demonstrated parser impact, defense in depth.

Only claim impact you can demonstrate with the reproducer.
