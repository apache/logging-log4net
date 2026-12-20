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

// netstandard has no System.Web
#if NET462_OR_GREATER

using System;
using System.Diagnostics;
using System.IO;
using System.Web;

using log4net.Appender;
using log4net.Core;
using log4net.Layout;

using NUnit.Framework;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for <see cref="AspNetTraceAppender"/>.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class AspNetTraceAppenderTest
{
  /// <summary>
  /// Detaches the hand-built request and stops the forwarding again.
  /// </summary>
  [TearDown]
  public void TearDown()
  {
    HttpContext.Current = null;
    ForwardToDiagnosticsTrace(false);
  }

  /// <summary>
  /// ASP.NET can forward a record to <c>System.Diagnostics.Trace</c>, where the default listener
  /// stops at a NUL, so the rest of the record was lost.
  /// </summary>
  [TestCase(false)]
  [TestCase(true)]
  public void NulInMessageAndCategoryIsEscaped(bool isWarning)
  {
    HttpContext.Current = new(new HttpRequest("page.aspx", "http://localhost/page.aspx", string.Empty),
      new HttpResponse(TextWriter.Null));
    HttpContext.Current.Trace.IsEnabled = true;
    ForwardToDiagnosticsTrace(true);
    AspNetTraceAppender appender = new() { Layout = new PatternLayout("%message") };
    appender.ActivateOptions();
    using StringWriter forwarded = new();
    using TextWriterTraceListener listener = new(forwarded);
    Trace.Listeners.Add(listener);
    try
    {
      appender.DoAppend(new LoggingEvent(new()
      {
        Level = isWarning ? Level.Warn : Level.Info,
        Message = "adm\0in",
        LoggerName = "Au\0th"
      }));
    }
    finally
    {
      Trace.Listeners.Remove(listener);
    }

    Assert.That(forwarded.ToString(), Contains.Substring(@"adm\0in").Using(StringComparison.Ordinal));
    Assert.That(forwarded.ToString(), Contains.Substring(@"Au\0th").Using(StringComparison.Ordinal));
  }

  /// <summary>Does what <c>writeToDiagnosticsTrace="true"</c> in a web.config does.</summary>
  private static void ForwardToDiagnosticsTrace(bool isEnabled)
    => typeof(TraceContext).Invoke("SetWriteToDiagnosticsTrace", [isEnabled]);
}
#endif // NET462_OR_GREATER
