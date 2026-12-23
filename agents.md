# Agent Usage Guidelines

## Subagent Usage

When implementing features or solving problems, I should avoid creating multiple layers of subagents that open more subagents for final summaries. Instead:

1. Complete the task directly within a single agent context
2. Provide comprehensive final output in one response
3. Include all relevant documentation and implementation details in the main response
4. Only use subagents for preliminary research, analysis, or when specific tools are needed that aren't available in the main agent

### Important Notes on Subagent Usage

Subagents may be used for individual tasks, but it's important to avoid repeating work steps. This issue likely occurs when requirements are removed from the context during processing. To prevent this redundancy:

- Document work steps in a runtime file (like this one) to track progress
- Ensure each subagent focuses on distinct aspects of the problem
- Avoid re-implementing functionality that has already been addressed

## Work Step Tracking

A new file WORK_STEP_TRACKING.md has been created to document work steps during runtime and prevent repetition of tasks. This helps maintain progress without unnecessary repetition when requirements are removed from context during processing.

## Documentation Creation

When creating documentation files:
1. Create all necessary documentation in a single comprehensive response
2. Include file creation steps directly in the main implementation response
3. Avoid opening additional agents solely to generate documentation files

## Implementation Approach

For future tasks, I will follow these guidelines:
- Implement solutions directly with full documentation in one agent
- Use subagents only for specific analysis or tool requirements
- Ensure that final outputs include all necessary information without requiring additional subagent calls