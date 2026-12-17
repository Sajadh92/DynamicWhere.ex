<!-- Generated from llms.txt section 24 by build/skill/generate.mjs. Do not edit. -->

## 24. Token vaults

```
IDwTokenVault                                       interface, DynamicWhere.ex.Policies.Tokens
  string GetOrCreate(string scope, string value);     stable token for scope + value

DwToken                                             static class; helpers for vault implementations
  New()                                -> string    32 lowercase hex characters from 16 RandomNumberGenerator bytes
  KeyFor(string scope, string value)   -> string    "<scope>:<lowercase hex SHA-256 of the UTF-8 value>"
                                                    blank scope → ArgumentException; null value → ArgumentNullException
  KeyFor(string scope, string value, byte[] key)    "hmac:<scope>:<64 lowercase hex>" (3.3.0); HMAC-SHA256 under the
                                       -> string    key over UTF8(scope), one zero byte, UTF8(value), so one value in
                                                    two scopes shares no digest. Blank scope → ArgumentException;
                                                    null value or key → ArgumentNullException; key under
                                                    MinimumKeyLength → ArgumentException
  RequireKey(byte[] key)               -> byte[]    (3.3.0) returns a copy, so a caller clearing or reusing its array
                                                    cannot re-key a running vault. null → ArgumentNullException;
                                                    under MinimumKeyLength → ArgumentException
  MinimumKeyLength : const int = 16                 (3.3.0) the fewest bytes a vault key may have
  KeyedPrefix      : const string = "hmac:"         (3.3.0) what a keyed mapping's key starts with

InMemoryTokenVault : IDwTokenVault                  sealed class; parameterless constructor
  GetOrCreate(string scope, string value)  -> string
  Count    : int                                     mappings held
  Clear()  -> void                                   forgets every mapping; tests only (reissues every token)
```

- `InMemoryTokenVault` is process-local, thread-safe and unbounded (no eviction).
  - It draws a random 32-byte key of its own per instance and stores under `KeyFor(scope, value, key)` (3.3.0), so a
    memory dump holds keyed digests rather than plain ones. Nothing to configure, and no API change: its mappings die
    with the process, so the key can too.
  - Raw values are never keys.
  - Tokens are lost on restart, and two instances or processes issue different tokens for one value.
- `RedisTokenVault` (Redis package) and `EfTokenVault` (EF Core package) keep tokens across restarts and instances.
  Each takes a key in a constructor of its own (3.3.0, sections 27 and 28); the constructors that do not take one are
  unchanged and store under the unkeyed `KeyFor`.
- **Why a durable vault wants a key (3.3.0).** The unkeyed key is a plain digest, and a tokenized column is nearly
  always drawn from a space small enough to hash whole — phone numbers, national identifiers, card numbers. So a copy
  of the store, a backup or a replica or a dump, gives back every value in it, and with them the value behind every
  token ever issued. Under a key held outside the store, in configuration or a secret manager, the store and the key
  have to be taken together. Guard the store as you would guard the column it protects either way.
  - **Adoption keeps every token already issued.** A keyed vault meeting a value with no keyed mapping looks up the
    unkeyed mapping too, and the token found there is the one written under the keyed key, so yesterday's export
    still lines up with today's. The unkeyed mapping stays until `retireUnkeyed` is true; a retiring vault deletes it
    the first time it meets the value, whether it wrote the keyed mapping or found it.
  - **Roll out in two steps:** give every instance the key, then turn `retireUnkeyed` on. An instance still running
    without the key mints a *new* token for a value whose unkeyed mapping is gone, and a value first met while keyed
    and unkeyed instances run side by side can end up with two tokens.
  - Unkeyed mappings of values never met again stay until an operator deletes them — Redis: `HSCAN` the token hash
    and delete the fields that do not match `hmac:*`; SQL: delete the rows of `DwPolicyTokens` whose `Key` does not
    start with `hmac:` — knowing such a value gets a new token the next time it is met.
  - Changing the key re-issues every token, unless unkeyed mappings remain to adopt from. Another key is another
    vault.
- A vault is read on the query path, once per value per row, from many threads. A remote vault must cache in process.
- Implementation contract:
  - thread-safe;
  - return a stable, non-blank token, and store it before returning;
  - never return the input value;
  - throw when the store is unreachable.
- The interface has no reverse lookup.
- `InMemoryTokenVault`: a null `value` → `ArgumentNullException`; an empty string gets its own token.
- A tokenizing query while `DwPolicyOptions.TokenVault` is null → `MissingTokenVault` (22).

---

