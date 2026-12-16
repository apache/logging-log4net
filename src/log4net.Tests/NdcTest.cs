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
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using log4net.Tests.Util;
using log4net.Util;
using Xunit;

namespace log4net.Tests;

/// <summary>
/// Used for internal unit testing the <see cref="NDC"/> class.
/// </summary>
public class NdcTest
{
  /// <summary>
  /// Test regression (https://github.com/apache/logging-log4net/issues/245)
  /// </summary>
  [Fact]
  public void InheritTest()
  {
    NDC.Push("first");
    NDC.Push("last");
    System.Collections.Stack context = NDC.CloneStack();
    NDC.Clear();
    NDC.Inherit(context);
    Assert.Equal("last", NDC.Pop());
    Assert.Equal("first", NDC.Pop());
  }

  /// <summary>
  /// Each test starts with an empty stack on the test thread.
  /// </summary>
  public NdcTest() => NDC.Clear();

  /// <summary>
  /// An argument that fails to format gives the error text, as <see cref="ILog.InfoFormat(string, object?)"/> does.
  /// </summary>
  [Fact]
  public void PushFormatWithAnArgumentThatThrowsPushesTheErrorText()
  {
    // The format error is reported through the internal log.
    LogLog.ExecuteWithoutEmittingInternalMessages(
      () => Assert.Null(Record.Exception(() => NDC.PushFormat("{0}", new ThrowsUnrenderableException()))));
    Assert.StartsWith("<log4net.Error>", NDC.Pop(), StringComparison.Ordinal);
  }

  /// <summary>
  /// A date the culture's calendar cannot represent fails to format.
  /// </summary>
  [Fact]
  [SetCulture("ar-SA")]
  public void PushFormatWithADateOutsideTheCalendarPushesTheErrorText()
  {
    Assert.SkipUnless(CultureInfo.CurrentCulture.Calendar is UmAlQuraCalendar,
      "ar-SA does not default to the Um Al Qura calendar here");
    LogLog.ExecuteWithoutEmittingInternalMessages(
      () => Assert.Null(Record.Exception(() => NDC.PushFormat("{0}", new DateTime(2077, 11, 17)))));
    Assert.StartsWith("<log4net.Error>", NDC.Pop(), StringComparison.Ordinal);
  }

  /// <summary>
  /// A malformed format string gives the error text.
  /// </summary>
  [Fact]
  public void PushFormatWithAMalformedFormatPushesTheErrorText()
  {
    LogLog.ExecuteWithoutEmittingInternalMessages(
      () => Assert.Null(Record.Exception(() => NDC.PushFormat("{", 1))));
    Assert.StartsWith("<log4net.Error>", NDC.Pop(), StringComparison.Ordinal);
  }

  /// <summary>
  /// Null arguments push the format string unchanged.
  /// </summary>
  [Fact]
  public void PushFormatWithNullArgumentsPushesTheFormat()
  {
    NDC.PushFormat("a {0}", null!);
    Assert.Equal("a {0}", NDC.Pop());
  }

  /// <summary>
  /// A valid format is formatted in the thread's culture, as before.
  /// </summary>
  [Fact]
  [SetCulture("de-DE")]
  public void PushFormatUsesTheThreadCulture()
  {
    NDC.PushFormat("a {0}", 1234.5);
    Assert.Equal("a 1234,5", NDC.Pop());
  }

  /// <summary>
  /// A null format is misuse and still throws.
  /// </summary>
  [Fact]
  public void PushFormatWithANullFormatThrows()
    => Assert.Throws<ArgumentNullException>(() => NDC.PushFormat(null!, 1));

  /// <summary>
  /// <see cref="NDC"/> is hidden from IntelliSense to steer new code to <c>ThreadContext.Stacks</c>,
  /// without the warnings an <see cref="ObsoleteAttribute"/> would give existing callers.
  /// </summary>
  [Fact]
  public void NdcIsHiddenFromTheEditorButNotObsolete()
  {
    MemberInfo[] members =
    [
      typeof(NDC),
      .. typeof(NDC).DeclaredPublicMembers()
    ];

    Assert.Empty(members.Where(member => member.GetCustomAttribute<EditorBrowsableAttribute>()?.State
      != EditorBrowsableState.Never).Select(member => member.Name));
    Assert.Empty(members.Where(member => member.IsDefined(typeof(ObsoleteAttribute))).Select(member => member.Name));
  }
}