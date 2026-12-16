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

using System.Security.Principal;

using log4net.Core;

using Xunit;

namespace log4net.Tests.Core;

/// <summary>
/// Tests for <see cref="LoggingEvent.UserName"/>, whose name is resolved once for the process
/// identity and once per impersonated user rather than once per logging event.
/// </summary>
#if NET8_0_OR_GREATER
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
public class UserNameFixingTest
{
  /// <summary>
  /// The assumption the impersonation tests below rest on: running under a token - even the
  /// process's own - is observable as impersonation.
  /// </summary>
  [PlatformFact(TestPlatforms.Windows)]
  public void RunImpersonatedIsObservableAsImpersonation()
  {
    using WindowsIdentity identity = WindowsIdentity.GetCurrent();

    bool impersonating = WindowsIdentity.RunImpersonated(identity.AccessToken, () =>
    {
      using WindowsIdentity? current = WindowsIdentity.GetCurrent(ifImpersonating: true);
      return current is not null;
    });

    Assert.True(impersonating);
  }

  /// <summary>
  /// The UserName property matches the current Windows identity.
  /// </summary>
  [PlatformFact(TestPlatforms.Windows)]
  public void UserNameMatchesTheCurrentWindowsIdentity()
  {
    using WindowsIdentity identity = WindowsIdentity.GetCurrent();

    Assert.Equal(identity.Name, CreateEvent().UserName);
  }

  /// <summary>
  /// The UserName is stable across multiple events (cached, not resolved each time).
  /// </summary>
  [PlatformFact(TestPlatforms.Windows)]
  public void UserNameIsStableAcrossEvents()
  {
    string first = CreateEvent().UserName;

    Assert.Equal(first, CreateEvent().UserName);
  }

  /// <summary>
  /// While impersonating, the UserName is correctly resolved to the impersonated user's identity.
  /// </summary>
  [PlatformFact(TestPlatforms.Windows)]
  public void UserNameIsResolvedWhileImpersonating()
  {
    using WindowsIdentity identity = WindowsIdentity.GetCurrent();
    string expected = identity.Name;

    string actual = WindowsIdentity.RunImpersonated(
      identity.AccessToken,
      () => CreateEvent().UserName);

    Assert.Equal(expected, actual);
  }

  /// <summary>
  /// An event logged while impersonating takes the user name with it when it is fixed, even though
  /// <see cref="FixFlags.Partial"/> does not ask for it. Fixing is the last point at which the
  /// identity that logged the event is known: a buffering appender reads the property later, from
  /// the thread flushing the buffer.
  /// </summary>
  [PlatformFact(TestPlatforms.Windows)]
  public void UserNameIsCapturedWhenFixingAnImpersonatedEvent()
  {
    using WindowsIdentity identity = WindowsIdentity.GetCurrent();
    string expected = identity.Name;

    LoggingEvent loggingEvent = WindowsIdentity.RunImpersonated(identity.AccessToken, () =>
    {
      LoggingEvent impersonatedEvent = CreateEvent();
      impersonatedEvent.Fix = FixFlags.Partial;
      return impersonatedEvent;
    });

    // Read outside the impersonation, as a buffering appender would.
    Assert.Equal(expected, loggingEvent.UserName);
  }

  /// <summary>
  /// The same holds when nothing at all is fixed, which skips most of FixVolatileData but still
  /// locks the cache.
  /// </summary>
  [PlatformFact(TestPlatforms.Windows)]
  public void UserNameIsCapturedWhenFixingNothingOnAnImpersonatedEvent()
  {
    using WindowsIdentity identity = WindowsIdentity.GetCurrent();
    string expected = identity.Name;

    LoggingEvent loggingEvent = WindowsIdentity.RunImpersonated(identity.AccessToken, () =>
    {
      LoggingEvent impersonatedEvent = CreateEvent();
      impersonatedEvent.Fix = FixFlags.None;
      return impersonatedEvent;
    });

    Assert.Equal(expected, loggingEvent.UserName);
  }

  /// <summary>
  /// The process identity name may only be resolved on a thread that is not impersonating.
  /// Seeding it from an impersonating thread would report that user for every later event in
  /// the process, including events raised on threads that impersonate nobody.
  /// </summary>
  [PlatformFact(TestPlatforms.Windows)]
  public void ImpersonationDoesNotSeedTheProcessUserName()
  {
    string? saved = typeof(LoggingEvent).GetFieldValue<string?>("_processUserName");
    try
    {
      typeof(LoggingEvent).SetFieldValue("_processUserName", null);
      using WindowsIdentity identity = WindowsIdentity.GetCurrent();

      WindowsIdentity.RunImpersonated(identity.AccessToken, () => CreateEvent().UserName);

      Assert.Null(typeof(LoggingEvent).GetFieldValue<string?>("_processUserName"));
    }
    finally
    {
      typeof(LoggingEvent).SetFieldValue("_processUserName", saved);
    }
  }

  private static LoggingEvent CreateEvent()
    => new(typeof(UserNameFixingTest), null, "UserNameFixingTest", Level.Info, "message", null);
}
