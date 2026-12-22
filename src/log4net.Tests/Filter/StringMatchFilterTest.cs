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
using System.Globalization;

using System.Xml;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Filter;
using log4net.Repository;
using log4net.Util;

using NUnit.Framework;

namespace log4net.Tests.Filter;

/// <summary>
/// Tests for <see cref="StringMatchFilter"/>
/// </summary>
[TestFixture]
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
  [Test]
  public void AMatchThatBacktracksIsAbandoned()
  {
    StringMatchFilter filter = new() { RegexToMatch = CatastrophicPattern, MatchTimeoutMillis = 50 };
    filter.ActivateOptions();

    Stopwatch stopwatch = Stopwatch.StartNew();
    FilterDecision decision = FilterDecision.Accept;
    LogLog.ExecuteWithoutEmittingInternalMessages(() => decision = filter.Decide(CreateEvent(CraftedMessage)));
    stopwatch.Stop();

    Assert.That(decision, Is.EqualTo(FilterDecision.Neutral));
    Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(30)));
  }

  /// <summary>
  /// Abandoning the match must not be silent, but it must also not report once per event: the
  /// condition repeats for every event that reaches the filter.
  /// </summary>
  [Test]
  [NonParallelizable]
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

    Assert.That(
      messages.ConvertAll(m => m.Message).FindAll(m => m.IndexOf("was abandoned", StringComparison.Ordinal) >= 0),
      Has.Count.EqualTo(1));
  }

  /// <summary>
  /// A pattern that does not backtrack has to keep working, with the decision unchanged.
  /// </summary>
  [Test]
  public void AMatchingPatternStillDecides()
  {
    StringMatchFilter filter = new() { RegexToMatch = "cat", AcceptOnMatch = true };
    filter.ActivateOptions();

    Assert.That(filter.Decide(CreateEvent("the cat sat")), Is.EqualTo(FilterDecision.Accept));
    Assert.That(filter.Decide(CreateEvent("the dog sat")), Is.EqualTo(FilterDecision.Neutral));
  }

  /// <summary>
  /// The deadline bounds how long one crafted event holds the appender lock, so it has to be
  /// finite by default and short enough to matter.
  /// </summary>
  [Test]
  public void MatchTimeoutMillisDefaultsToAFiniteValue()
    => Assert.That(new StringMatchFilter().MatchTimeoutMillis, Is.EqualTo(50));

  /// <summary>
  /// An abandoned match leaves the chain to decide unless the operator says otherwise, so the
  /// default has to stay Neutral.
  /// </summary>
  [Test]
  public void TimeoutDecisionDefaultsToNeutral()
    => Assert.That(new StringMatchFilter().TimeoutDecision, Is.EqualTo(FilterDecision.Neutral));

  /// <summary>
  /// The content decides whether the deadline is reached, so an allowlist that treats an abandoned
  /// match as a non-match lets content suppress its own record. TimeoutDecision is how such a
  /// chain fails towards logging instead.
  /// </summary>
  [TestCase(FilterDecision.Deny, TestName = "AnAbandonedMatchIsDecidedByTimeoutDecisionDeny")]
  [TestCase(FilterDecision.Accept, TestName = "AnAbandonedMatchIsDecidedByTimeoutDecisionAccept")]
  [TestCase(FilterDecision.Neutral, TestName = "AnAbandonedMatchIsDecidedByTimeoutDecisionNeutral")]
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

    Assert.That(decision, Is.EqualTo(timeoutDecision));
  }

  /// <summary>
  /// A linguistic search skips ignorable characters, so content could otherwise force a substring
  /// match that no ordinal reader of the same log would make.
  /// </summary>
  [TestCase("\0", TestName = "ANulDoesNotForceASubstringMatch")]
  [TestCase("­", TestName = "ASoftHyphenDoesNotForceASubstringMatch")]
  [TestCase("​", TestName = "AZeroWidthSpaceDoesNotForceASubstringMatch")]
  public void AnIgnorableCharacterDoesNotForceASubstringMatch(string ignorable)
  {
    StringMatchFilter filter = new() { StringToMatch = "password", AcceptOnMatch = true };
    filter.ActivateOptions();

    Assert.That(filter.Decide(CreateEvent($"pass{ignorable}word")), Is.EqualTo(FilterDecision.Neutral));
  }

  /// <summary>
  /// The ordinal comparison must not break the match it exists to protect.
  /// </summary>
  [Test]
  public void AnExactSubstringStillMatches()
  {
    StringMatchFilter filter = new() { StringToMatch = "password", AcceptOnMatch = true };
    filter.ActivateOptions();

    Assert.That(filter.Decide(CreateEvent("a password here")), Is.EqualTo(FilterDecision.Accept));
    Assert.That(filter.Decide(CreateEvent("nothing here")), Is.EqualTo(FilterDecision.Neutral));
  }

  /// <summary>
  /// A case-insensitive pattern pairs I with i under every culture; Turkish and Azeri do not.
  /// </summary>
  [TestCase("")]
  [TestCase("az")]
  [TestCase("en-US")]
  [TestCase("tr-TR")]
  public void ACaseInsensitivePatternDoesNotFollowTheCulture(string culture)
  {
    StringMatchFilter filter = ActivateUnderCulture("(?i)admin", culture);

    Assert.That(filter.Decide(CreateEvent("login of admin")), Is.EqualTo(FilterDecision.Accept));
    Assert.That(filter.Decide(CreateEvent("login of ADMIN")), Is.EqualTo(FilterDecision.Accept));
    Assert.That(filter.Decide(CreateEvent("login of ADM\u0130N")), Is.EqualTo(FilterDecision.Neutral), "capital I with a dot");
  }

  /// <summary>
  /// A pattern that spells out the Turkish letters matches them, as the manual says.
  /// </summary>
  [TestCase("")]
  [TestCase("tr-TR")]
  public void APatternCanSpellOutTheTurkishLetters(string culture)
  {
    StringMatchFilter filter = ActivateUnderCulture("(?i)adm[i\u0130]n", culture);

    Assert.That(filter.Decide(CreateEvent("login of admin")), Is.EqualTo(FilterDecision.Accept));
    Assert.That(filter.Decide(CreateEvent("login of ADMIN")), Is.EqualTo(FilterDecision.Accept));
    Assert.That(filter.Decide(CreateEvent("login of ADM\u0130N")), Is.EqualTo(FilterDecision.Accept));
  }

  /// <summary>
  /// Pin: without <c>(?i)</c> a pattern is case sensitive under every culture.
  /// </summary>
  [TestCase("")]
  [TestCase("tr-TR")]
  public void APatternIsCaseSensitiveByDefault(string culture)
  {
    StringMatchFilter filter = ActivateUnderCulture("admin", culture);

    Assert.That(filter.Decide(CreateEvent("login of admin")), Is.EqualTo(FilterDecision.Accept));
    Assert.That(filter.Decide(CreateEvent("login of ADMIN")), Is.EqualTo(FilterDecision.Neutral));
  }

  /// <summary>
  /// 0 is the documented opt-out that restores unbounded matching; a negative deadline has no
  /// meaning and is rejected rather than being reinterpreted.
  /// </summary>
  [Test]
  public void MatchTimeoutMillisRejectsNegativeValuesButAllowsZero()
  {
    StringMatchFilter filter = new();

    Assert.That(() => filter.MatchTimeoutMillis = -1, Throws.TypeOf<ArgumentOutOfRangeException>());

    filter.MatchTimeoutMillis = 0;
    Assert.That(filter.MatchTimeoutMillis, Is.EqualTo(0));
  }

  /// <summary>
  /// A decision outside the enum would leave the appender's filter loop without a way forward.
  /// </summary>
  [Test]
  public void TimeoutDecisionRejectsAnUndefinedValue()
    => Assert.That(() => new StringMatchFilter().TimeoutDecision = (FilterDecision)5,
      Throws.TypeOf<ArgumentOutOfRangeException>());

  /// <summary>
  /// From configuration an undefined decision is reported and the default kept.
  /// </summary>
  [Test]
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
    Assert.That(filter.TimeoutDecision, Is.EqualTo(FilterDecision.Neutral));
    Assert.That(internalLog.Exists(entry => entry.Message.IndexOf("timeoutDecision", StringComparison.OrdinalIgnoreCase) >= 0), Is.True);
  }

  /// <summary>
  /// The three defined decisions are accepted.
  /// </summary>
  [TestCase(FilterDecision.Deny)]
  [TestCase(FilterDecision.Accept)]
  [TestCase(FilterDecision.Neutral)]
  public void TimeoutDecisionAcceptsTheDefinedValues(FilterDecision decision)
    => Assert.That(new StringMatchFilter { TimeoutDecision = decision }.TimeoutDecision, Is.EqualTo(decision));

  /// <summary>
  /// Activates an accepting filter under a culture, since the pattern is compiled there.
  /// </summary>
  private static StringMatchFilter ActivateUnderCulture(string regexToMatch, string culture)
  {
    StringMatchFilter filter = new() { RegexToMatch = regexToMatch };
    CultureInfo previous = CultureInfo.CurrentCulture;
    CultureInfo.CurrentCulture = new(culture);
    try
    {
      filter.ActivateOptions();
    }
    finally
    {
      CultureInfo.CurrentCulture = previous;
    }
    return filter;
  }

  private static LoggingEvent CreateEvent(string message)
    => new(new LoggingEventData { Level = Level.Info, Message = message, LoggerName = "TestLogger" });
}
