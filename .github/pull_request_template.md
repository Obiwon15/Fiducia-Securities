# Pull Request

## 1. PR Title

Use a clear and descriptive title.

**Format:**
`[Ticket-ID]: Short description of change`

**Example:**
`SEC-nnnn Fix duplicate journal posting during retry` (replace `nnnn` with the ticket number)

> The pipeline scans the PR **title and body** for a ticket ID matching
> `[A-Z]+-[0-9]+` and uses the first match it finds. Put the real ticket in the
> title so the wrong ID is never picked up from prose further down. The example
> above deliberately uses `nnnn` so an unfilled template cannot satisfy that
> check with a placeholder ID.

---

## 2. Description / Summary

### What does this PR change?

<!-- Provide a clear summary of the change. -->

### Why is this change required?

<!-- Explain the problem, requirement, or reason for the change. -->

---

## 3. Related Ticket

**Jira / Issue Link:**

<!-- Add the Jira ticket, GitHub issue, incident, or technical debt reference. -->

---

## 4. Type of Change

Select all that apply:

* [ ] Feature
* [ ] Bug Fix
* [ ] Refactoring
* [ ] Performance Improvement
* [ ] Security Fix
* [ ] Configuration / Infrastructure
* [ ] Database Change
* [ ] Documentation

---

## 5. Technical Implementation

### Implementation Approach

<!-- Briefly explain how the change was implemented. -->

### Architectural / Design Decisions

<!-- Highlight important technical decisions, trade-offs, or design considerations. -->

### New Dependencies

* [ ] No new dependencies introduced
* [ ] New dependencies introduced and documented

**Details:**

<!-- List new packages, libraries, services, or dependencies where applicable. -->

---

## 6. Database Impact

* [ ] No database changes
* [ ] Schema changes included
* [ ] Database migration included
* [ ] Data migration / backfill required
* [ ] Index changes included
* [ ] Rollback script included where applicable
* [ ] Locking / downtime impact considered
* [ ] Large-table impact considered

### Database Change Details

<!-- Describe tables, columns, indexes, migrations, scripts, or data changes. -->

### Rollback Consideration

<!-- Explain how database changes can be safely rolled back where applicable. -->

---

## 7. API / Contract Impact

* [ ] No API or contract changes
* [ ] New endpoint introduced
* [ ] Existing endpoint modified
* [ ] Request contract changed
* [ ] Response contract changed
* [ ] Event / message contract changed
* [ ] Swagger / OpenAPI documentation updated
* [ ] Downstream consumers identified
* [ ] Backward compatibility maintained
* [ ] Breaking change introduced and documented

### API / Contract Details

<!-- Describe affected endpoints, payloads, events, consumers, or compatibility considerations. -->

---

## 8. Testing

* [ ] Unit tests added / updated
* [ ] Integration tests added / updated where applicable
* [ ] Existing automated tests are passing
* [ ] Important edge cases have been tested
* [ ] Acceptance criteria have been validated

Run the same command CI runs before pushing:

```bash
bash scripts/test.sh
```

### Test Coverage

<!-- Describe the major scenarios covered by tests. -->

### Unit Test Exception

If unit tests were not added, provide justification below.

<!-- PRs should not be approved without appropriate unit tests unless an exception is explicitly justified. -->

---

## 9. Test Evidence

Provide evidence that demonstrates the change works as expected.

Where applicable, include:

* Screenshots
* API request / response
* Swagger / Postman evidence
* Automated test results
* Relevant application logs
* Database query results

### Evidence

<!-- Paste evidence, screenshots, logs, test output, or links here. -->

---

## 10. Developer Self-Review

Before requesting review, confirm the following:

* [ ] I have reviewed my own code changes and PR diff
* [ ] The implementation satisfies the acceptance criteria
* [ ] Naming is clear and consistent
* [ ] Error handling has been considered
* [ ] Appropriate unit tests have been added or updated
* [ ] All relevant tests are passing
* [ ] No debug code remains
* [ ] No unnecessary commented-out code remains
* [ ] No dead or unused code has been introduced
* [ ] No unnecessary files are included in this PR
* [ ] No credentials, secrets, tokens, or sensitive configuration have been committed
* [ ] Database impact has been reviewed where applicable
* [ ] API / contract impact has been reviewed where applicable
* [ ] Breaking changes have been clearly documented

---

## Reviewer Notes

<!-- Add any specific areas you want reviewers to pay particular attention to. -->
