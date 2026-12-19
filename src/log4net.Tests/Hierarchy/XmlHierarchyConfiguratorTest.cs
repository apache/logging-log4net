/*
 *
 * Licensed to the Apache Software Foundation (ASF) under one
 * or more contributor license agreements.  See the NOTICE file
 * distributed with this work for additional information
 * regarding copyright ownership.  The ASF licenses this file
 * to you under the Apache License, Version 2.0 (the
 * "License"); you may not use this file except in compliance
 * with the License.  You may obtain a copy of the License at
 *
 *   http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing,
 * software distributed under the License is distributed on an
 * "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY
 * KIND, either express or implied.  See the License for the
 * specific language governing permissions and limitations
 * under the License.
 *
*/

using System.Xml;
using NUnit.Framework;

using log4net.Repository.Hierarchy;
using log4net.Tests.Appender;

namespace log4net.Tests.Hierarchy;

[TestFixture]
public class XmlHierarchyConfiguratorTest
{
  public string? TestProp { set; get; }

  [Test]
  [Platform(Include="Win")]
  public void EnvironmentOnWindowsIsCaseInsensitive()
  {
    SetTestPropWithPath();
    Assert.That(TestProp, Is.Not.EqualTo("Path="));
  }

  [Test]
  [Platform(Include="Unix")]
  public void EnvironmentOnUnixIsCaseSensitive()
  {
    SetTestPropWithPath();
    Assert.That(TestProp, Is.EqualTo("Path="));
  }

  private void SetTestPropWithPath()
  {
    XmlDocument doc = new();
    XmlElement el = doc.CreateElement("param");
    el.SetAttribute("name", "TestProp");
    el.SetAttribute("value", "Path=${path}");
    new TestConfigurator(null!).PublicSetParameter(el, this);
  }

  /// <summary>A subclass can parse a logger outside a configuration pass. The logger then takes its appenders at once.</summary>
  [Test]
  public void ALoggerParsedOutsideAConfigurationPassTakesItsAppendersAtOnce()
  {
    Repository.Hierarchy.Hierarchy hierarchy = new();
    XmlDocument doc = new();
    doc.LoadXml($"""
      <log4net>
        <appender name="Counting" type="{typeof(CountingAppender).AssemblyQualifiedName}" />
        <root>
          <appender-ref ref="Counting" />
        </root>
        <logger name="Audit" additivity="false" />
      </log4net>
      """);

    new TestConfigurator(hierarchy).PublicParseRoot(doc.DocumentElement!["root"]!);
    new TestConfigurator(hierarchy).PublicParseLogger(doc.DocumentElement!["logger"]!);

    Assert.That(hierarchy.Root.GetAppender("Counting"), Is.Not.Null);
    Assert.That(((Logger)hierarchy.GetLogger("Audit")).Additivity, Is.False);
  }

  // workaround for the members being protected
  private sealed class TestConfigurator(Repository.Hierarchy.Hierarchy hierarchy) : XmlHierarchyConfigurator(hierarchy)
  {
    public void PublicParseRoot(XmlElement element) => ParseRoot(element);

    public void PublicParseLogger(XmlElement element) => ParseLogger(element);

    public void PublicSetParameter(XmlElement element, object target) 
    {
      SetParameter(element, target);
    }
  }
}
