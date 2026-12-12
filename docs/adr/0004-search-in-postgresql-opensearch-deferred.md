# ADR-0004: Listings search in PostgreSQL, OpenSearch deferred

Status: accepted

## Context
Search is filter-heavy (route, dates, weight, reward, category) with light free text. Expected early volume is thousands of listings, not millions.

## Decision
Use indexed PostgreSQL queries (`ILIKE` for text) behind an `ISearchService` abstraction, with short-lived caching on listing pages. Do not operate OpenSearch yet.

## Consequences
- (+) One less stateful system; transactional consistency with the listing data.
- (−) No typo tolerance, stemming, or relevance tuning. Arabic and English matching is substring-based.
- Trigger to revisit: p95 list latency above 400 ms at expected load (see `tests/load/browse.js`), or a product need for fuzzy/relevance ranking. Swap the implementation behind `ISearchService`; no caller changes.
