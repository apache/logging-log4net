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
using System.Diagnostics;

using System.Xml;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Filter;
using log4net.Repository;
using log4net.Util;

using Xunit;

namespace log4net.Tests.Filter;

/// <summary>
/// Tests for <see cref="StringMatchFilter"/>
/// </summary>
public class StringMatchFilterTest
{
  /// <summary>
  /// A pattern that backtracks, with an input that makes it do so. Matching this without a deadline
  /// runs for longer than any test would wait.
  /// </summary>
  private const string CatastrophicPattern = "^(a+)+$";

  private const string CraftedMessage = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa!";

  /// <summary>
  /// The match runs while the appender lock is held, so one that backtracks has to be abandoned
  /// rather than holding the thread. The event is then left to the rest of the filter chain.
  /// </summary>
  [Fact]
  public void AMatchThatBacktracksIsAbandoned()
  {
    StringMatchFilter filter = new() { RegexToMatch = CatastrophicPattern, MatchTimeoutMillis = 50 };
    filter.ActivateOptions();

    Stopwatch stopwatch = Stopwatch.StartNew();
    FilterDecision decision = FilterDecision.Accept;
    LogLog.ExecuteWithoutEmittingInternalMessages(() => decision = filter.Decide(CreateEvent(CraftedMessage)));
    stopwatch.Stop();

    Assert.Equal(FilterDecision.Neutral, decision);
    Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30));
  }

  /// <summary>
  /// Abandoning the match must not be silent, but it must also not report once per event: the
  /// condition repeats for every event that reaches the filter.
  /// </summary>
  [Fact]
  public void AnAbandonedMatchIsReportedOnce()
  {
    StringMatchFilter filter = new() { RegexToMatch = CatastrophicPattern, MatchTimeoutMillis = 50 };
    filter.ActivateOptions();

    List<LogLog> messages = [];
    LogLog.ExecuteWithoutEmittingInternalMessages(() =>
    {
      using LogLog.LogReceivedAdapter _ = new(messages);
      filter.Decide(CreateEvent(CraftedMessage));
      filter.Decide(CreateEvent(CraftedMessage));
      filter.Decide(CreateEvent(CraftedMessage));
    });

    Assert.Single(messages.ConvertAll(m => m.Message).FindAll(m => m.IndexOf("was abandoned", StringComparison.Ordinal) >= 0));
  }

  /// <summary>
  /// A pattern that does not backtrack has to keep working, with the decision unchanged.
  /// </summary>
  [Fact]
  public void AMatchingPatternStillDecides()
  {
    StringMatchFilter filter = new() { RegexToMatch = "cat", AcceptOnMatch = true };
    filter.ActivateOptions();

    Assert.Equal(FilterDecision.Accept, filter.Decide(CreateEvent("the cat sat")));
    Assert.Equal(FilterDecision.Neutral, filter.Decide(CreateEvent("the dog sat")));
  }

  /// <summary>
  /// The deadline bounds how long one crafted event holds the appender lock, so it has to be
  /// finite by default and short enough to matter.
  /// </summary>
  [Fact]
  public void MatchTimeoutMillisDefaultsToAFiniteValue()
    => Assert.Equal(50, new StringMatchFilter().MatchTimeoutMillis);

  /// <summary>
  /// An abandoned match leaves the chain to decide unless the operator says otherwise, so the
  /// default has to stay Neutral.
  /// </summary>
  [Fact]
  public void TimeoutDecisionDefaultsToNeutral()
    => Assert.Equal(FilterDecision.Neutral, new StringMatchFilter().TimeoutDecision);

  /// <summary>
  /// The content decides whether the deadline is reached, so an allowlist that treats an abandoned
  /// match as a non-match lets content suppress its own record. TimeoutDecision is how such a
  /// chain fails towards logging instead.
  /// </summary>
  [Theory]
  [InlineData(FilterDecision.Deny)] // AnAbandonedMatchIsDecidedByTimeoutDecisionDeny
  [InlineData(FilterDecision.Accept)] // AnAbandonedMatchIsDecidedByTimeoutDecisionAccept
  [InlineData(FilterDecision.Neutral)] // AnAbandonedMatchIsDecidedByTimeoutDecisionNeutral
  public void AnAbandonedMatchIsDecidedByTimeoutDecision(FilterDecision timeoutDecision)
  {
    StringMatchFilter filter = new()
    {
      RegexToMatch = CatastrophicPattern,
      MatchTimeoutMillis = 50,
      TimeoutDecision = timeoutDecision
    };
    filter.ActivateOptions();

    FilterDecision decision = FilterDecision.Accept;
    LogLog.ExecuteWithoutEmittingInternalMessages(() => decision = filter.Decide(CreateEvent(CraftedMessage)));

    Assert.Equal(timeoutDecision, decision);
  }

  /// <summary>
  /// A linguistic search skips ignorable characters, so content could otherwise force a substring
  /// match that no ordinal reader of the same log would make.
  /// </summary>
  [Theory]
  [InlineData("\0")] // ANulDoesNotForceASubstringMatch
  [InlineData("­")] // ASoftHyphenDoesNotForceASubstringMatch
  [InlineData("​")] // AZeroWidthSpaceDoesNotForceASubstringMatch
  public void AnIgnorableCharacterDoesNotForceASubstringMatch(string ignorable)
  {
    StringMatchFilter filter = new() { StringToMatch = "password", AcceptOnMatch = true };
    filter.ActivateOptions();

    Assert.Equal(FilterDecision.Neutral, filter.Decide(CreateEvent($"pass{ignorable}word")));
  }

  /// <summary>
  /// The ordinal comparison must not break the match it exists to protect.
  /// </summary>
  [Fact]
  public void AnExactSubstringStillMatches()
  {
    StringMatchFilter filter = new() { StringToMatch = "password", AcceptOnMatch = true };
    filter.ActivateOptions();

    Assert.Equal(FilterDecision.Accept, filter.Decide(CreateEvent("a password here")));
    Assert.Equal(FilterDecision.Neutral, filter.Decide(CreateEvent("nothing here")));
  }

  /// <summary>
  /// 0 is the documented opt-out that restores unbounded matching; a negative deadline has no
  /// meaning and is rejected rather than being reinterpreted.
  /// </summary>
  [Fact]
  public void MatchTimeoutMillisRejectsNegativeValuesButAllowsZero()
  {
    StringMatchFilter filter = new();

    Assert.Throws<ArgumentOutOfRangeException>(() => filter.MatchTimeoutMillis = -1);

    filter.MatchTimeoutMillis = 0;
    Assert.Equal(0, filter.MatchTimeoutMillis);
  }

  /// <summary>
  /// A decision outside the enum would leave the appender's filter loop without a way forward.
  /// </summary>
  [Fact]
  public void TimeoutDecisionRejectsAnUndefinedValue()
    => Assert.Throws<ArgumentOutOfRangeException>(() => new StringMatchFilter().TimeoutDecision = (FilterDecision)5);

  /// <summary>
  /// From configuration an undefined decision is reported and the default kept.
  /// </summary>
  [Fact]
  public void TimeoutDecisionFromConfigurationKeepsNeutralForAnUndefinedValue()
  {
    XmlDocument config = new();
    config.LoadXml(
      """
      <log4net>
        <appender name="MemoryAppender" type="log4net.Appender.MemoryAppender, log4net">
          <filter type="log4net.Filter.StringMatchFilter, log4net">
            <stringToMatch value="x" />
            <timeoutDecision value="5" />
          </filter>
        </appender>
        <root>
          <appender-ref ref="MemoryAppender" />
        </root>
      </log4net>
      """);
    ILoggerRepository repository = LogManager.CreateRepository(Guid.NewGuid().ToString());
    List<LogLog> internalLog = [];

    using (new LogLog.LogReceivedAdapter(internalLog))
    {
      LogLog.ExecuteWithoutEmittingInternalMessages(() => XmlConfigurator.Configure(repository, config["log4net"]!));
    }

    StringMatchFilter filter = (StringMatchFilter)((AppenderSkeleton)repository.GetAppenders()[0]).FilterHead!;
    Assert.Equal(FilterDecision.Neutral, filter.TimeoutDecision);
    Assert.True(internalLog.Exists(entry => entry.Message.IndexOf("timeoutDecision", StringComparison.OrdinalIgnoreCase) >= 0));
  }

  /// <summary>
  /// The three defined decisions are accepted.
  /// </summary>
  [Theory]
  [InlineData(FilterDecision.Deny)]
  [InlineData(FilterDecision.Accept)]
  [InlineData(FilterDecision.Neutral)]
  public void TimeoutDecisionAcceptsTheDefinedValues(FilterDecision decision)
    => Assert.Equal(decision, new StringMatchFilter { TimeoutDecision = decision }.TimeoutDecision);

  private static LoggingEvent CreateEvent(string message)
    => new(new LoggingEventData { Level = Level.Info, Message = message, LoggerName = "TestLogger" });
}
