/**
 * The task lists a task-list step is judged against: the conversation's when `TChatApp` provides them
 * (`provideTaskListHistory`), else those of the reply being drawn. Shared by the run that decides whether a step
 * shows as a card (`TToolRun`) and the step itself (`TTaskListCall`), so the two never disagree.
 */
import { computed, type ComputedRef } from 'vue'
import { taskListHistory, useTaskListHistory, type TaskListSnapshot } from '../../headless/task-list'
import { useMessageToolCalls } from './sub-agent-view'

export function useConversationTaskLists(): ComputedRef<readonly TaskListSnapshot[]> {
  const provided = useTaskListHistory()
  const messageCalls = useMessageToolCalls()
  return computed(() =>
    provided?.value
    ?? taskListHistory([{ id: '', role: 'assistant', content: '', createdAt: '', toolCalls: [...messageCalls.value] }]),
  )
}
