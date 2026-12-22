import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "From Validation",
  description:
    "Every rule enforced on the From of a Filter, Summary or Segment run on a dictionary of named sources — the name, the source it finds, its row type, and what a policy refuses by tier and in a dry run.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/validation/from/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/validation/from">
      <h1>From Validation</h1>
      <p>
        New in <strong>3.8.0</strong>. The <code>From</code> of a{" "}
        <Link href="/docs/classes/filter"><code>Filter</code></Link>, a{" "}
        <Link href="/docs/classes/summary"><code>Summary</code></Link> or a{" "}
        <Link href="/docs/classes/segment"><code>Segment</code></Link> is
        checked by a call on a dictionary of named sources, and by{" "}
        <Link href="/docs/extensions/from"><code>From&lt;T&gt;</code></Link>,
        before any other clause is read and before any SQL runs. A broken rule
        throws a <code>LogicException</code> with the listed error code. The
        tables are in the order the checks run. A typed call on{" "}
        <code>IQueryable&lt;T&gt;</code> never reads <code>From</code>, so none
        of this applies to it.
      </p>

      <h2 id="name">The name</h2>
      <table>
        <thead>
          <tr>
            <th>Rule</th>
            <th>Error Code</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>
              The shape, and then the dictionary, must not be{" "}
              <code>null</code>
            </td>
            <td><code>ArgumentNullException</code></td>
          </tr>
          <tr>
            <td>
              <code>From</code> is trimmed, and must then be at most 256
              characters
            </td>
            <td><code>InvalidFrom</code></td>
          </tr>
          <tr>
            <td>
              A null or blank <code>From</code> needs something to stand in for
              it. Without a policy that is the sole source of a one-entry
              dictionary
            </td>
            <td><code>InvalidFrom</code></td>
          </tr>
          <tr>
            <td>
              Under a policy, a null or blank <code>From</code> is refused when{" "}
              <code>RequireFrom</code> is set. Otherwise{" "}
              <code>DefaultFrom</code> stands in when one is set, and otherwise
              the sole source of a one-entry dictionary
            </td>
            <td><code>InvalidFrom</code></td>
          </tr>
        </tbody>
      </table>
      <p>
        <code>InvalidFrom</code> carries the message{" "}
        <code>FromMustHasValidSource</code>. Without a policy no configuration
        is read: <code>RequireFrom</code> and <code>DefaultFrom</code> are{" "}
        <Link href="/docs/policies/configuration#from">policy options</Link>,
        and belong to the guarded handle alone.
      </p>

      <h2 id="source">The source</h2>
      <table>
        <thead>
          <tr>
            <th>Rule</th>
            <th>Error Code</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>
              One source must answer to the name: a key the dictionary itself
              finds for it, or else the one key equal to it once the key is
              trimmed, ignoring case. Two keys that differ only in case or outer
              spaces are refused when neither is written exactly
            </td>
            <td><code>FromSourceNotFound(&#123;from&#125;)</code></td>
          </tr>
          <tr>
            <td>
              The key must not hold <code>null</code>. A key written exactly as
              the name ends the lookup, so another spelling of it is not tried
            </td>
            <td><code>FromSourceNotFound(&#123;from&#125;)</code></td>
          </tr>
          <tr>
            <td>
              For <code>From&lt;T&gt;</code>, <code>T</code> must be the
              source&apos;s exact element type. A base type, an interface or{" "}
              <code>object</code> is not
            </td>
            <td><code>FromSourceNotFound(&#123;from&#125;)</code></td>
          </tr>
          <tr>
            <td>
              The rows must be of a class other than <code>string</code> and{" "}
              <code>object</code>, and the source an{" "}
              <code>IQueryable&lt;T&gt;</code> of that class. A value type, an
              interface, the result of <code>Cast&lt;object&gt;()</code> and a
              wrapper that is not generic are refused
            </td>
            <td><code>FromSourceMustBeClassType(&#123;from&#125;)</code></td>
          </tr>
        </tbody>
      </table>
      <p>
        The messages are <code>{`FromSource[{from}]NotFound`}</code> and{" "}
        <code>{`FromSource[{from}]ElementTypeMustBeReferenceType`}</code>, where{" "}
        <code>&#123;from&#125;</code> is the trimmed name as the request sent
        it. The asynchronous methods are <code>async</code>, so each of these
        arrives in the task. Once the source is found, the typed method it is
        handed to checks the rest of the request, by the page of each shape.
      </p>
      <p>
        The name in a message is text a caller wrote, so every control
        character, format character and line or paragraph separator in it is
        written as <code>\u</code> and four lowercase hex digits, the way{" "}
        <Link href="/docs/policies/configuration#audit-refusals">a refused name is recorded in the audit</Link>.
        A <code>From</code> holding a line feed answers with{" "}
        <code>\u000a</code> in its place, so a name cannot start a line of its
        own in a log that writes the message. A name with no such character is
        answered as it was sent.
      </p>

      <Code lang="csharp">{`var sources = new Dictionary<string, IQueryable>
{
    ["Orders"] = db.Orders,
    ["Totals"] = db.Orders.Select(o => o.Total),    // IQueryable<decimal>
};

sources.ToListDynamic(new Filter { From = " orders " });   // runs: trimmed, case ignored
sources.ToListDynamic(new Filter { From = "Invoices" });   // FromSource[Invoices]NotFound
sources.ToListDynamic(new Filter { From = "Totals" });     // FromSource[Totals]ElementTypeMustBeReferenceType
sources.ToListDynamic(new Filter());                       // FromMustHasValidSource: two sources, no name
sources.From<Customer>("Orders");                          // FromSource[Orders]NotFound: another row type`}</Code>

      <h2 id="require-policy">A type that requires a policy</h2>
      <p>
        Without a policy, a source whose row type is marked{" "}
        <code>[DwEntity(RequirePolicy = true)]</code> is refused once it is
        found, with a <code>PolicyException</code> <code>PolicyRequired</code>.
        Its <code>FieldPath</code> is the name the request sent, or the sole key
        when it sent none, and never the CLR type name: the caller chose a key
        and never saw the type behind it.
      </p>

      <h2 id="policy">Under a policy</h2>
      <p>
        On <code>PolicySources</code>, the handle{" "}
        <code>sources.ApplyPolicy(context)</code> returns, the name and the
        source are checked as above, and what the gate refuses is a{" "}
        <code>PolicyException</code> with <code>FromSourceDenied</code> (27).
        The tier decides what a refusal says.
      </p>
      <table>
        <thead>
          <tr>
            <th>The name</th>
            <th><code>Convenience</code></th>
            <th><code>Strict</code></th>
            <th>Dry run, either tier</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>
              matches no source, or <code>From&lt;T&gt;</code> asks for another
              row type
            </td>
            <td><code>FromSourceNotFound(&#123;from&#125;)</code></td>
            <td>
              <code>FromSourceDenied</code>, <code>FieldPath</code>{" "}
              <code>&quot;*&quot;</code>, no <code>SourceOrigin</code>
            </td>
            <td><code>FromSourceNotFound(&#123;from&#125;)</code></td>
          </tr>
          <tr>
            <td>
              is not exposed in <code>Entities</code> with the source&apos;s row
              type, while <code>RequireCatalogForFrom</code> is set
            </td>
            <td>
              <code>FromSourceDenied</code>, <code>FieldPath</code> the name,{" "}
              <code>SourceOrigin</code>{" "}
              <code>DwPolicyOptions.RequireCatalogForFrom</code>
            </td>
            <td>the refusal of the first row</td>
            <td>recorded, and the query runs</td>
          </tr>
          <tr>
            <td>
              names a type marked <code>[DwEntity(RefuseFrom = true)]</code>
            </td>
            <td>
              <code>FromSourceDenied</code>, <code>FieldPath</code> the name,{" "}
              <code>SourceOrigin</code>{" "}
              <code>DwEntityAttribute(RefuseFrom = true)</code>
            </td>
            <td>the refusal of the first row</td>
            <td>recorded, and the query runs</td>
          </tr>
          <tr>
            <td>
              names a source no request can run on: its rows are not of a
              class, or it is not an <code>IQueryable&lt;T&gt;</code> of them
            </td>
            <td><code>FromSourceMustBeClassType(&#123;from&#125;)</code></td>
            <td>the refusal of the first row</td>
            <td><code>FromSourceMustBeClassType(&#123;from&#125;)</code></td>
          </tr>
        </tbody>
      </table>
      <ul>
        <li>
          Under <code>Strict</code>, outside a dry run, the four rows are one
          answer, member for member, so a caller cannot tell a table that does
          not exist from one it may not read, or from one the host listed and
          no request can run on. <code>Feature</code> is <code>None</code>, and{" "}
          <code>Segment</code> for a segment.
        </li>
        <li>
          The reason is never lost. <code>LastTrace</code> holds a{" "}
          <code>Denied</code> decision under the name sent, with the reason{" "}
          <code>Unlisted From source</code>,{" "}
          <code>DwPolicyOptions.RequireCatalogForFrom</code>,{" "}
          <code>DwEntityAttribute(RefuseFrom = true)</code> or{" "}
          <code>From source is not a typed query of a class</code>, and{" "}
          <Link href="/docs/policies/configuration#audit-refusals"><code>AuditRefusals</code></Link>{" "}
          writes one audit event for each refusal, under the name sent and the
          row type the source holds.
        </li>
        <li>
          A dry run hides nothing: there is nothing to read behind a name that
          matches no source, or in a source no request can run on, so each of
          those is its plain error.
        </li>
        <li>
          The last row is the host&apos;s mistake and not the caller&apos;s, and
          it fails on the first call. Outside <code>Strict</code> it is a{" "}
          <code>LogicException</code> that names the source. Under{" "}
          <code>Strict</code> an answer of its own would tell a caller that the
          name is listed, so it is refused as the first row is, and the trace
          and the audit say why.
        </li>
      </ul>

      <h2 id="base-type">A source typed as a base class</h2>
      <p>
        A source is governed by the policy of its own element type, exactly as
        a typed <code>ApplyPolicy&lt;T&gt;</code> is. A source the host typed as
        a base class, with <code>Cast&lt;BaseRow&gt;()</code> or as an{" "}
        <code>IQueryable&lt;BaseRow&gt;</code>, is read under the policy of{" "}
        <code>BaseRow</code>, even where every row in it is of a derived type.
      </p>
      <Code lang="csharp">{`var sources = new Dictionary<string, IQueryable>
{
    ["Managers"] = db.Managers,                    // IQueryable<Manager>: Manager's policy
    ["People"]   = db.Managers.Cast<Employee>(),   // IQueryable<Employee>: Employee's policy
};`}</Code>
      <ul>
        <li>
          Nothing a derived type declares applies to such a source: its{" "}
          <code>RefuseFrom</code>, its <code>RequirePolicy</code>, its forced
          scope and the policies of its own fields are not read. With{" "}
          <code>Manager</code> marked <code>RefuseFrom</code> above,{" "}
          <code>People</code> is still read as a root.
        </li>
        <li>
          The catalogue compares the same type:{" "}
          <code>RequireCatalogForFrom</code> exposes <code>People</code> when{" "}
          <code>Entities</code> answers the name with <code>Employee</code>.
        </li>
        <li>
          The other direction is inherited. A derived type with no{" "}
          <code>[DwEntity]</code> of its own takes its base type&apos;s,{" "}
          <code>RefuseFrom</code> included, and one that declares its own
          replaces it.
        </li>
        <li>
          List a source by the type whose policy it must obey.
        </li>
      </ul>

      <h2 id="join-targets">Join targets under the catalogue</h2>
      <p>
        With <code>RequireCatalogForFrom</code> set, the{" "}
        <Link href="/docs/validation/join">joins</Link> of a request run through{" "}
        <code>PolicySources</code> resolve their targets among the exposed
        sources only. A target outside the catalogue is refused exactly as one
        the host never listed: <code>JoinTargetDenied</code> under{" "}
        <code>Strict</code>, <code>JoinTargetNotFound(&#123;target&#125;)</code>{" "}
        under <code>Convenience</code>. A dry run joins it and records the
        decision. <code>RefuseFrom</code> is not read for a join target:{" "}
        <code>[DwEntity(RefuseJoins = true)]</code> closes that.
      </p>
      <ul>
        <li>
          The exposed sources are worked out from the dictionary for each
          joined request and kept by none. A key the host removes is gone from
          the joins of the next request on the same handle, as it is gone as a
          root.
        </li>
        <li>
          A target that is not an <code>IQueryable&lt;T&gt;</code> of its own
          row type, as a wrapper that is not generic is not, is refused by a
          guarded query: <code>JoinTargetDenied</code> under <code>Strict</code>,
          as a target the host never listed, and{" "}
          <code>JoinSourceMustBeClassType(&#123;target&#125;)</code> under{" "}
          <code>Convenience</code>.
        </li>
        <li>
          A guarded query names a target that matches nothing by at most its
          first 256 characters, in <code>JoinTargetNotFound</code> and in the
          trace, with <code>…</code> after them when it was longer. A longer key
          the host did list is still joined.
        </li>
        <li>
          Without a policy, a join target whose row type is marked{" "}
          <code>[DwEntity(RequirePolicy = true)]</code> is refused with{" "}
          <code>PolicyRequired</code>, and its <code>FieldPath</code> is the
          target the request wrote, as for the root.
        </li>
      </ul>

      <Callout tone="warn" title="Startup validation checks the default">
        A <code>DefaultFrom</code> the gate refuses fails every request that
        omits <code>From</code>, and under <code>Strict</code> with a refusal
        that names nothing.{" "}
        <Link href="/docs/policies/configuration#validate"><code>ValidateModel</code></Link>{" "}
        reports it as an error at startup: a default outside the catalogue while{" "}
        <code>RequireCatalogForFrom</code> is set, and one naming a type that
        declares <code>RefuseFrom</code>. A default beside{" "}
        <code>RequireFrom</code>, which is never read, is a warning.
      </Callout>

      <h2 id="related">Related</h2>
      <ul>
        <li>
          <Link href="/docs/extensions/from"><code>.From&lt;T&gt;</code> extension</Link>
        </li>
        <li>
          <Link href="/docs/policies/configuration#from">Policy configuration</Link>,{" "}
          <code>RequireFrom</code>, <code>DefaultFrom</code> and{" "}
          <code>RequireCatalogForFrom</code>
        </li>
        <li>
          <Link href="/docs/policies/attributes#refuse-from">Refusing a type as a root</Link>
        </li>
        <li>
          <Link href="/docs/validation/join">Join validation</Link>
        </li>
        <li>
          <Link href="/docs/errors">Error Codes</Link> — the message each code
          carries.
        </li>
      </ul>
    </DocPage>
  );
}
