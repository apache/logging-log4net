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

using System.Text;

using log4net.Appender;

using Xunit;

namespace log4net.Tests.Appender;

/// <summary>
/// Tests for the encoding <see cref="ColoredConsoleAppender"/> writes with.
/// </summary>
public class ColoredConsoleAppenderTest
{
  private const string FullwidthLessThan = "\uff1c";

  /// <summary>Redirected output may be parsed, so a character the code page lacks is escaped.</summary>
  [Fact]
  public void RedirectedOutputEscapesWhatTheCodePageLacks()
    => Assert.Equal(Encoding.ASCII.GetBytes(@"\uff1c"),
      GetWriterEncoding(Encoding.GetEncoding(28591), true).GetBytes(FullwidthLessThan));

  /// <summary>A console window keeps what the code page makes of the character.</summary>
  [Fact]
  public void AConsoleWindowKeepsTheBestFit()
    => Assert.Equal(new byte[] { 0x3C },
      GetWriterEncoding(Encoding.GetEncoding(28591), false).GetBytes(FullwidthLessThan));

  /// <summary>The fallback has to be set before the preamble is hidden: the wrapper cannot take one.</summary>
  [Fact]
  public void RedirectedUtf8HasNoPreambleAndKeepsTheFallback()
  {
    Encoding encoding = GetWriterEncoding(new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), true);

    Assert.Empty(encoding.GetPreamble());
    Assert.Equal(Encoding.ASCII.GetBytes(@"\ud800"), encoding.GetBytes("\ud800"));
  }

  private static Encoding GetWriterEncoding(Encoding consoleEncoding, bool isRedirected)
    => typeof(ColoredConsoleAppender).Invoke<Encoding>(nameof(GetWriterEncoding), [consoleEncoding, isRedirected]);
}
