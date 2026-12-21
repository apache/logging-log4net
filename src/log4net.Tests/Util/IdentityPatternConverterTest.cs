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
using System.Collections.Generic;
using System.Security;
using System.Security.Principal;

using log4net.Util;

using NUnit.Framework;

using static log4net.Tests.TestThreads;

namespace log4net.Tests.Util;

/// <summary>
/// Tests <c>%identity</c> in a <see cref="PatternString"/>.
/// </summary>
[TestFixture]
public sealed class IdentityPatternConverterTest
{
  /// <summary>
  /// A principal whose name cannot be read shows the marker instead of failing the pattern.
  /// </summary>
  [TestCaseSource(nameof(UnreadableNameExceptions))]
  public void AnUnreadableNameShowsNotAvailable(Exception thrown)
    => Assert.That(FormatAs(new TestPrincipal(() => throw thrown)), Is.EqualTo("NOT AVAILABLE"));

  /// <summary>
  /// The exception behind the marker is in the internal debug output.
  /// </summary>
  [Test]
  [NonParallelizable]
  public void AnUnreadableNameIsInTheInternalDebugOutput()
  {
    InvalidOperationException thrown = new("The principal cannot be read.");
    List<LogLog> messages = [];
    bool wasDebugging = LogLog.InternalDebugging;
    LogLog.InternalDebugging = true;
    try
    {
      using LogLog.LogReceivedAdapter adapter = new(messages);
      _ = FormatAs(new TestPrincipal(() => throw thrown));
    }
    finally
    {
      LogLog.InternalDebugging = wasDebugging;
    }

    Assert.That(messages.ConvertAll(m => m.Exception), Does.Contain(thrown));
  }

  /// <summary>
  /// Without internal debugging an unreadable name reports nothing, so no line for each use of the pattern.
  /// </summary>
  [Test]
  [NonParallelizable]
  public void AnUnreadableNameReportsNothingWithoutInternalDebugging()
  {
    List<LogLog> messages = [];
    bool wasDebugging = LogLog.InternalDebugging;
    LogLog.InternalDebugging = false;
    try
    {
      using LogLog.LogReceivedAdapter adapter = new(messages);
      _ = FormatAs(new TestPrincipal(() => throw new InvalidOperationException("The principal cannot be read.")));
    }
    finally
    {
      LogLog.InternalDebugging = wasDebugging;
    }

    Assert.That(
      messages.FindAll(m => m.Message.StartsWith("Exception while trying to get current thread principal", StringComparison.Ordinal)),
      Is.Empty);
  }

  /// <summary>
  /// Pin, passes without the fix too: the exception caught before still shows the marker.
  /// </summary>
  [Test]
  public void ASecurityExceptionStillShowsNotAvailable()
    => Assert.That(FormatAs(new TestPrincipal(() => throw new SecurityException())), Is.EqualTo("NOT AVAILABLE"));

  /// <summary>
  /// Pin, passes without the fix too: the name of the principal.
  /// </summary>
  [Test]
  public void TheNameOfThePrincipalIsWritten()
    => Assert.That(FormatAs(new TestPrincipal(() => "alice")), Is.EqualTo("alice"));

  /// <summary>
  /// Pin, passes without the fix too: a missing principal, identity or name writes nothing.
  /// </summary>
  [TestCaseSource(nameof(PrincipalsWithoutAName))]
  public void AMissingPrincipalIdentityOrNameWritesNothing(IPrincipal? principal)
    => Assert.That(FormatAs(principal), Is.Empty);

  /// <summary>
  /// Pin, passes without the fix too: a fatal exception still leaves the pattern.
  /// </summary>
  [Test]
  [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2201:Do not raise reserved exception types")]
  public void AFatalExceptionLeavesThePattern()
  {
    Exception? caught = null;

    RunAs("Reader", new TestPrincipal(() => throw new OutOfMemoryException()), () =>
    {
      try
      {
        _ = new PatternString("%identity").Format();
      }
      catch (OutOfMemoryException e)
      {
        caught = e;
      }
    });

    Assert.That(caught, Is.Not.Null);
  }

  /// <summary>
  /// Exceptions that the converter did not catch before.
  /// </summary>
  private static IEnumerable<TestCaseData> UnreadableNameExceptions()
    => [
      Named(new InvalidOperationException("The principal cannot be read.")),
      Named(new PlatformNotSupportedException()),
      Named(new ObjectDisposedException("identity")),
    ];

  /// <summary>
  /// A test case named after the type of <paramref name="thrown"/>, whose message may hold a newline.
  /// </summary>
  private static TestCaseData Named(Exception thrown) => new TestCaseData(thrown).SetName($"{{m}}({thrown.GetType().Name})");

  /// <summary>
  /// No principal, a principal without an identity, and an identity without a name.
  /// </summary>
  private static IEnumerable<TestCaseData> PrincipalsWithoutAName()
    => [
      new TestCaseData(new object?[] { null }).SetName("{m}(no principal)"),
      new TestCaseData(new TestPrincipal((IIdentity?)null)).SetName("{m}(no identity)"),
      new TestCaseData(new TestPrincipal(() => null)).SetName("{m}(no name)"),
    ];

  /// <summary>
  /// Formats <c>%identity</c> on a thread whose principal is <paramref name="principal"/>.
  /// </summary>
  private static string FormatAs(IPrincipal? principal)
  {
    string formatted = "unset";
    RunAs("Reader", principal,
      () => LogLog.ExecuteWithoutEmittingInternalMessages(() => formatted = new PatternString("%identity").Format()));
    return formatted;
  }
}
