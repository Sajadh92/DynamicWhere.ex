import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import Callout from "@/components/Callout";

export const metadata: Metadata = {
  title: "Join Validation",
  description:
    "Every rule enforced on JoinBy and JoinCondition — unique Sort, alias, allowlisted target, On keys and their types, and the rules of a Join chain.",
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/validation/join/" },
};

export default function Page() {
  return (
    <DocPage pathname="/docs/validation/join">
      <h1>Join Validation</h1>
      <p>
        Every{" "}
        <Link href="/docs/classes/join-by"><code>JoinBy</code></Link> in the{" "}
        <code>Joins</code> of a <code>Filter</code> or a <code>Summary</code>, and
        every one given to{" "}
        <Link href="/docs/extensions/join"><code>Join</code></Link>, is checked
        before any SQL runs. Any broken rule throws a <code>LogicException</code>{" "}
        with the listed error code. The tables are in the order the checks run: the
        list first, then each join in <code>Sort</code> order, its alias, its
        target and its <code>On</code> keys.
      </p>

      <h2 id="list">The list</h2>
      <table>
        <thead>
          <tr>
            <th>Rule</th>
            <th>Error Code</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>Neither <code>Joins</code> nor an <code>On</code> list may hold a null entry</td>
            <td><code>NullEntry(Joins)</code> / <code>NullEntry(On)</code></td>
          </tr>
          <tr>
            <td>
              <code>Type</code> must be <code>Inner</code> or <code>Left</code>
            </td>
            <td><code>InvalidJoinType</code></td>
          </tr>
          <tr>
            <td>
              A request with <code>Joins</code> must go through an overload that
              takes <code>joinSources</code>
            </td>
            <td><code>JoinSourcesRequired</code></td>
          </tr>
          <tr>
            <td><code>Sort</code> values must be unique</td>
            <td><code>JoinsUniqueSort</code></td>
          </tr>
        </tbody>
      </table>

      <h2 id="alias">Alias</h2>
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
              Must be a plain identifier — a letter or underscore, then letters,
              digits or underscores — and not a{" "}
              <Link href="/docs/errors">word the expression parser keeps</Link>,
              such as <code>new</code>, <code>and</code> or <code>not</code>, in
              any letter case
            </td>
            <td><code>InvalidJoinAlias</code></td>
          </tr>
          <tr>
            <td>
              Must not be the name of a property of the root entity nor, under a
              policy, one of its <code>[DwAlias]</code> names, in any letter case
            </td>
            <td>
              <code>JoinAliasCollidesWithRootMember(&#123;alias&#125;)</code>
            </td>
          </tr>
          <tr>
            <td>Must be unique among the joins, in any letter case</td>
            <td><code>DuplicateJoinAlias(&#123;alias&#125;)</code></td>
          </tr>
        </tbody>
      </table>

      <h2 id="target">Target and its source</h2>
      <table>
        <thead>
          <tr>
            <th>Rule</th>
            <th>Error Code</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>Target</code> must not be empty</td>
            <td><code>InvalidJoinTarget</code></td>
          </tr>
          <tr>
            <td>
              Must be a key of <code>joinSources</code>. Letter case is ignored
              while only one key matches
            </td>
            <td><code>JoinTargetNotFound(&#123;target&#125;)</code></td>
          </tr>
          <tr>
            <td>The source must be a query of a class, not of a value or a string</td>
            <td><code>JoinSourceMustBeClassType(&#123;target&#125;)</code></td>
          </tr>
          <tr>
            <td>
              Under <code>ApplyPolicy</code>, the source must be an{" "}
              <code>IQueryable&lt;T&gt;</code> of its own row type, which a
              wrapper that is not generic is not (3.8.0)
            </td>
            <td>
              <code>JoinSourceMustBeClassType(&#123;target&#125;)</code>, and
              under <code>Strict</code> <code>JoinTargetDenied</code>
            </td>
          </tr>
          <tr>
            <td>
              The root and the source must both be EF Core queries or both be in
              memory
            </td>
            <td><code>JoinProviderMismatch(&#123;target&#125;)</code></td>
          </tr>
          <tr>
            <td>
              <code>IgnoreQueryFilters()</code> must be on every joined query or on
              none. Checked once every join has passed the rules below
            </td>
            <td><code>JoinQueryFiltersMismatch(&#123;target&#125;)</code></td>
          </tr>
        </tbody>
      </table>

      <h2 id="on">On keys</h2>
      <table>
        <thead>
          <tr>
            <th>Rule</th>
            <th>Error Code</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><code>On</code> must hold at least one condition</td>
            <td><code>JoinMustHaveConditions</code></td>
          </tr>
          <tr>
            <td><code>On</code> must hold at most eight</td>
            <td><code>JoinHasTooManyConditions(8)</code></td>
          </tr>
          <tr>
            <td>
              <code>LeftField</code> must exist on the root, or on a join earlier
              in <code>Sort</code> order when it starts with that join&apos;s alias.{" "}
              <code>RightField</code> must exist on the target, written without the
              join&apos;s own alias
            </td>
            <td><code>InvalidField</code></td>
          </tr>
          <tr>
            <td>Neither path may pass through, or end on, a collection</td>
            <td><code>JoinFieldCannotBeCollection</code></td>
          </tr>
          <tr>
            <td>
              Each path must end on a single value, not on an entity and not on an
              alias alone
            </td>
            <td><code>JoinFieldMustBeComparable</code></td>
          </tr>
          <tr>
            <td>
              The two types must be one type, or numbers that widen to one.{" "}
              <code>int?</code> joins <code>int</code>, and <code>int</code> joins{" "}
              <code>long</code>. <code>string</code> does not join{" "}
              <code>int</code>, nor <code>decimal</code> <code>double</code>
            </td>
            <td><code>IncompatibleJoinKeyTypes(...)</code></td>
          </tr>
        </tbody>
      </table>

      <h2 id="clauses">The alias in the other clauses</h2>
      <p>
        <code>ConditionGroup</code>, <code>Orders</code>, <code>GroupBy</code> and{" "}
        <code>Selects</code> name a joined field as{" "}
        <code>&quot;alias.Field&quot;</code>, and keep the rules of their own
        pages.
      </p>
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
              The alias alone, without a field, is allowed only in the{" "}
              <code>Selects</code> of a dynamic result
            </td>
            <td><code>InvalidField</code></td>
          </tr>
          <tr>
            <td>
              The <code>Selects</code> of a typed result must not name an alias. See{" "}
              <Link href="/docs/validation/select#typed">Select rules</Link>
            </td>
            <td>
              <code>TypedSelectCannotProjectJoinedField(&#123;field&#125;)</code>
            </td>
          </tr>
        </tbody>
      </table>

      <h2 id="chain">A chain started by <code>Join</code> (3.7.0)</h2>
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
              One target name must be one query for the whole chain. Build the
              sources dictionary once and pass it to every <code>Join</code>
            </td>
            <td><code>JoinSourceMustBeOneQuery(&#123;target&#125;)</code></td>
          </tr>
          <tr>
            <td>
              After <code>Page</code> the chain takes no other clause. A projection
              and the method that ends the chain may still follow
            </td>
            <td><code>JoinedQueryAlreadyPaged</code></td>
          </tr>
          <tr>
            <td>
              The filter or summary that ends the chain must bring no{" "}
              <code>Joins</code> of its own
            </td>
            <td><code>JoinsBelongInJoin</code></td>
          </tr>
        </tbody>
      </table>
      <p>
        Two <code>Join</code> calls may use the same <code>Sort</code>: it orders
        the joins inside one call, and a later call always follows an earlier one.
      </p>

      <Callout tone="warn" title="A policy adds rules of its own">
        Under <code>ApplyPolicy</code> a field the caller may not join on is refused
        with <code>FieldDeniedForJoin</code>, a key that repeats on both sides, or
        more joins than <code>MaxJoins</code>, with <code>CapExceeded</code>, and a type marked{" "}
        <code>[DwEntity(RefuseJoins = true)]</code> with <code>JoinsRefused</code>{" "}
        or <code>JoinTargetDenied</code>. These are{" "}
        <code>PolicyException</code>s. See{" "}
        <Link href="/docs/classes/join-by#policy">Joins under a policy</Link>.
        Since 3.8.0 a guarded query names a target that matches nothing by at
        most its first 256 characters, in{" "}
        <code>JoinTargetNotFound(&#123;target&#125;)</code> and in the trace.
        Without a policy, a target whose row type is marked{" "}
        <code>[DwEntity(RequirePolicy = true)]</code> is refused with{" "}
        <code>PolicyRequired</code>, and since 3.8.0 its <code>FieldPath</code>{" "}
        is the target the request wrote, not the CLR type name.
      </Callout>

      <h2 id="related">Related</h2>
      <ul>
        <li>
          <Link href="/docs/classes/join-by">JoinBy &amp; JoinCondition classes</Link>
        </li>
        <li>
          <Link href="/docs/enums/join-type">JoinType enum</Link>
        </li>
        <li>
          <Link href="/docs/extensions/join">Join extension</Link>
        </li>
        <li>
          <Link href="/docs/examples/joins">Dynamic Joins example</Link>
        </li>
        <li>
          <Link href="/docs/errors">Error Codes</Link> — the message each code
          carries.
        </li>
      </ul>
    </DocPage>
  );
}
