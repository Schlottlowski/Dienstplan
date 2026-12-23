# Document Changes to Agent Usage Guidelines and Work Step Tracking

## Summary
This issue documents changes made to the agents.md file regarding subagent usage guidelines and work step tracking to prevent issues with context requirements being removed during processing.

## Changes Made

### 1. Updated agents.md content
- Enhanced subagent usage guidelines to emphasize avoiding repeated work steps
- Added documentation about the importance of documenting work in runtime files
- Included explanation of how this prevents issues when requirements are removed from context
- Added reference to the new WORK_STEP_TRACKING.md file

### 2. Created WORK_STEP_TRACKING.md
- New file created to document work steps during runtime
- Helps prevent repetition of tasks
- Addresses the issue where problems occur when requirements are removed from context during processing

## Key Points
1. **Avoid Repeating Work Steps**: Subagents should not be used in a way that creates multiple layers opening more subagents for final summaries
2. **Document Work Progress**: Use runtime files to track progress and avoid redundant work
3. **Context Management**: Prevent issues when requirements are removed from context during processing
4. **Prevent Redundancy**: The new tracking file helps maintain progress without unnecessary repetition

## Labels
- documentation
- agents
- workflow