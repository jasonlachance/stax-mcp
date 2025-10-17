# Architecture Decision Records (ADRs)

This directory contains all Architecture Decision Records for the Stax MCP Server project.

## ADR Index

| ADR | Title | Date | Status | Impact |
|-----|-------|------|--------|--------|
| [ADR-001](./ADR-001-rate-limiting-approach.md) | Rate Limiting Approach | 2025-10-08 | Accepted | High |
| [ADR-002](./ADR-002-mcp-sdk-selection.md) | MCP SDK Selection | 2025-10-08 | Accepted | Critical |
| [ADR-004](./ADR-004-distributed-caching-strategy.md) | Distributed Caching Strategy | 2025-10-08 | Accepted | High |
| [ADR-005](./ADR-005-health-check-strategy.md) | Health Check Strategy | 2025-10-08 | Accepted | Medium |
| [ADR-006](./ADR-006-passwordless-redis-authentication.md) | Passwordless Redis Authentication with Managed Identity | 2025-10-16 | Accepted | High |
| [ADR-007](./ADR-007-docker-health-check-strategy.md) | Docker Compose Health Check Strategy | 2025-10-16 | Accepted | Low |

**Note:** ADR-003 (Container Performance Optimization) is planned for Phase 1 Week 1, before Dockerfile implementation work.

## ADR Status Definitions

- **Proposed:** Decision recommended but not yet implemented
- **Accepted:** Decision approved and ready for implementation
- **Implemented:** Decision has been implemented in code
- **Deprecated:** Decision no longer applicable
- **Superseded:** Replaced by a newer ADR

## How to Use ADRs

1. Read the Context section to understand the problem
2. Review the Options Evaluated to see alternatives
3. Understand the Decision and Rationale
4. Review Consequences (positive and negative)
5. Check Validation status for implementation readiness

## ADR Template

New ADRs should follow this structure:

```markdown
# ADR-XXX: Title

**Date:** YYYY-MM-DD
**Status:** Proposed/Accepted/Implemented
**Decision Makers:** Team Name
**Tags:** #tag1 #tag2

## Context
[Describe the problem and requirements]

## Options Evaluated
[List alternatives with pros/cons]

## Decision
[State the selected option and rationale]

## Consequences
[Describe positive and negative impacts]

## Validation
[List validation criteria and status]

## References
[External documentation links]
```

## Related Documentation

- [Phase 0 Summary](../PHASE0-SUMMARY.md)
- [POC Results](../POC-RESULTS.md)
- [MCP SDK Validation](../MCP-SDK-VALIDATION.md)
