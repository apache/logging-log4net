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

using log4net.Core;
using log4net.Filter;
using NUnit.Framework;

namespace log4net.Tests.Filter;

/// <summary>
/// Tests for <see cref="LoggerMatchFilter"/>
/// </summary>
[TestFixture]
public class LoggerMatchFilterTest
{
  /// <summary>
  /// Pin: the filter matches the start of the logger name, not only whole parts of it.
  /// </summary>
  [TestCase("Other", FilterDecision.Neutral)]
  [TestCase("shop.web", FilterDecision.Neutral)]
  [TestCase("Shop.Web", FilterDecision.Deny)]
  [TestCase("ShopWeb.Login", FilterDecision.Neutral)]
  [TestCase("Shop.Website", FilterDecision.Deny)]
  [TestCase("Shop.Web.Login", FilterDecision.Deny)]
  public void TheStartOfTheLoggerNameIsMatched(string loggerName, FilterDecision expected)
    => Assert.That(Decide(loggerName), Is.EqualTo(expected));

  /// <summary>
  /// A linguistic comparison skips these characters, so the name of another logger would match.
  /// </summary>
  [TestCase("Shop\u200B.Web", TestName = "AZeroWidthSpaceIsNotSkipped")]
  [TestCase("Sh\u00ADop.Web", TestName = "ASoftHyphenIsNotSkipped")]
  [TestCase("\u0001Shop.Web", TestName = "AControlCharacterIsNotSkipped")]
  public void AnIgnorableCharacterIsNotSkipped(string loggerName)
    => Assert.That(Decide(loggerName), Is.EqualTo(FilterDecision.Neutral));

  private static FilterDecision Decide(string loggerName)
  {
    LoggerMatchFilter filter = new() { LoggerToMatch = "Shop.Web", AcceptOnMatch = false };
    filter.ActivateOptions();
    return filter.Decide(new(new LoggingEventData { LoggerName = loggerName, Level = Level.Info }));
  }
}
