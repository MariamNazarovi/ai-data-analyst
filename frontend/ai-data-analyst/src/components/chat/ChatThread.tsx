import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../../api/client';
import { api, keys } from '../../api/endpoints';
import type { ChatMessage, ChatResponse, QueryResult } from '../../api/types';
import { formatDuration, formatRelative } from '../../lib/format';
import { ResultTable } from '../data/ResultTable';
import { Icon } from '../ui/Icon';
import { Button } from '../ui/primitives';
import { GeneratorBadge } from '../ui/StatusBadge';

interface ThreadMessage {
  id: string;
  role: 'user' | 'assistant' | 'error';
  content: string;
  interpretation?: string;
  executedSql?: string;
  result?: QueryResult;
  generatedBy?: string;
  model?: string;
  durationMs?: number;
  fallbackReason?: string;
  createdAt: string;
}

const FALLBACK_SUGGESTIONS = [
  'What are the most important insights?',
  'Are there any data quality problems?',
  'Which columns are most correlated?',
  'What are the biggest outliers?',
  'What recommendations can you give me?',
];

function fromStored(message: ChatMessage): ThreadMessage {
  return {
    id: message.id,
    role: message.role === 'User' ? 'user' : 'assistant',
    content: message.content,
    executedSql: message.executedSql,
    result: message.result,
    generatedBy: message.generatedBy,
    durationMs: message.durationMs,
    createdAt: message.createdAt,
  };
}

function fromResponse(response: ChatResponse): ThreadMessage {
  return {
    id: response.messageId,
    role: 'assistant',
    content: response.answer,
    interpretation: response.interpretation,
    executedSql: response.executedSql,
    result: response.result,
    generatedBy: response.generatedBy,
    model: response.model,
    durationMs: response.durationMs,
    fallbackReason: response.fallbackReason,
    createdAt: response.createdAt,
  };
}

/**
 * The evidence behind an answer: the query that ran and the rows it returned. Collapsed by default
 * so the conversation reads cleanly, but always one click away — which is the point of grounding.
 */
function Evidence({ message }: { message: ThreadMessage }) {
  if (!message.executedSql && !message.result) {
    return null;
  }

  return (
    <details className="evidence">
      <summary>Show the query and result</summary>
      <div className="stack">
        {message.interpretation && <p className="small secondary">Interpreted as: {message.interpretation}</p>}
        {message.executedSql && <pre className="code-block">{message.executedSql}</pre>}
        {message.result && (
          <>
            <ResultTable columns={message.result.columns} rows={message.result.rows} maxHeight={240} caption="Query result" />
            <span className="small muted">
              {message.result.rowCount} row{message.result.rowCount === 1 ? '' : 's'}
              {message.result.truncated && ' (truncated)'}
            </span>
          </>
        )}
      </div>
    </details>
  );
}

function MessageView({ message }: { message: ThreadMessage }) {
  if (message.role === 'user') {
    return (
      <div className="message user">
        <div className="message-avatar">
          <Icon name="user" size={15} />
        </div>
        <div className="message-bubble">
          <span className="message-text">{message.content}</span>
        </div>
      </div>
    );
  }

  return (
    <div className="message assistant" role={message.role === 'error' ? 'alert' : undefined}>
      <div className="message-avatar" style={message.role === 'error' ? { background: 'var(--status-critical)' } : undefined}>
        <Icon name={message.role === 'error' ? 'alert' : 'sparkles'} size={15} />
      </div>
      <div className="message-bubble">
        <span className="message-text">{message.content}</span>
        <Evidence message={message} />
        {message.fallbackReason && <span className="small muted">{message.fallbackReason}</span>}
        {message.role === 'assistant' && (
          <div className="message-meta">
            <GeneratorBadge generatedBy={message.generatedBy} model={message.model} />
            {message.durationMs !== undefined && <span>{formatDuration(message.durationMs)}</span>}
            <span>{formatRelative(message.createdAt)}</span>
          </div>
        )}
      </div>
    </div>
  );
}

export function ChatThread({ datasetId }: { datasetId: string }) {
  const queryClient = useQueryClient();
  const [conversationId, setConversationId] = useState<string | undefined>();
  const [messages, setMessages] = useState<ThreadMessage[]>([]);
  const [draft, setDraft] = useState('');
  const [sending, setSending] = useState(false);
  const scrollRef = useRef<HTMLDivElement>(null);

  const conversations = useQuery({ queryKey: keys.conversations(datasetId), queryFn: () => api.getConversations(datasetId) });
  const suggestions = useQuery({ queryKey: keys.suggestions(datasetId), queryFn: () => api.getSuggestions(datasetId) });

  useEffect(() => {
    scrollRef.current?.scrollTo({ top: scrollRef.current.scrollHeight, behavior: 'smooth' });
  }, [messages, sending]);

  const openConversation = async (id: string) => {
    setConversationId(id);
    const detail = await queryClient.fetchQuery({
      queryKey: keys.conversation(datasetId, id),
      queryFn: () => api.getConversation(datasetId, id),
    });
    setMessages(detail.messages.map(fromStored));
  };

  const startNew = () => {
    setConversationId(undefined);
    setMessages([]);
  };

  const send = async (question: string) => {
    const text = question.trim();

    if (!text || sending) {
      return;
    }

    setDraft('');
    setSending(true);
    setMessages((current) => [
      ...current,
      { id: `local-${Date.now()}`, role: 'user', content: text, createdAt: new Date().toISOString() },
    ]);

    try {
      const response = await api.ask(datasetId, text, conversationId);
      setConversationId(response.conversationId);
      setMessages((current) => [...current, fromResponse(response)]);
      void queryClient.invalidateQueries({ queryKey: keys.conversations(datasetId) });
    } catch (error) {
      const message = error instanceof ApiError ? error.message : 'Something went wrong while answering.';
      setMessages((current) => [
        ...current,
        { id: `error-${Date.now()}`, role: 'error', content: message, createdAt: new Date().toISOString() },
      ]);
    } finally {
      setSending(false);
    }
  };

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    void send(draft);
  };

  // Enter sends, Shift+Enter adds a line — the convention every chat interface has trained people on.
  const onKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key === 'Enter' && !event.shiftKey) {
      event.preventDefault();
      void send(draft);
    }
  };

  const starterQuestions = suggestions.data && suggestions.data.length > 0 ? suggestions.data : FALLBACK_SUGGESTIONS;

  return (
    <div className="chat-layout">
      <div className="card chat-sidebar">
        <Button icon="plus" onClick={startNew} style={{ marginBottom: 8 }}>
          New conversation
        </Button>
        <span className="nav-section" style={{ padding: '6px 4px' }}>
          History
        </span>
        {conversations.data?.length === 0 && <span className="small muted" style={{ padding: '0 4px' }}>No conversations yet.</span>}
        {conversations.data?.map((conversation) => (
          <button
            key={conversation.id}
            className={`conversation-item${conversation.id === conversationId ? ' active' : ''}`}
            onClick={() => void openConversation(conversation.id)}
            title={conversation.title}
          >
            {conversation.title}
          </button>
        ))}
      </div>

      <div className="card chat-panel">
        <div className="chat-messages" ref={scrollRef} aria-live="polite">
          {messages.length === 0 ? (
            <div className="state" style={{ margin: 'auto' }}>
              <div className="state-icon">
                <Icon name="message" size={20} />
              </div>
              <h3>Ask a question about this dataset</h3>
              <p>
                Questions become a query against your data. Every answer comes with the SQL that ran and the rows it
                returned, so any figure can be checked.
              </p>
              <div className="suggestions">
                {starterQuestions.map((suggestion) => (
                  <button key={suggestion} className="suggestion" onClick={() => void send(suggestion)}>
                    {suggestion}
                  </button>
                ))}
              </div>
            </div>
          ) : (
            messages.map((message) => <MessageView key={message.id} message={message} />)
          )}

          {sending && (
            <div className="message assistant">
              <div className="message-avatar">
                <Icon name="sparkles" size={15} />
              </div>
              <div className="message-bubble" aria-label="Working on an answer">
                <span className="typing">
                  <span />
                  <span />
                  <span />
                </span>
              </div>
            </div>
          )}
        </div>

        <form className="chat-composer" onSubmit={onSubmit}>
          <label htmlFor="chat-input" className="sr-only">
            Your question
          </label>
          <textarea
            id="chat-input"
            className="textarea"
            rows={1}
            placeholder="e.g. Which category has the highest total revenue?"
            value={draft}
            maxLength={1000}
            onChange={(event) => setDraft(event.target.value)}
            onKeyDown={onKeyDown}
            disabled={sending}
          />
          <Button type="submit" variant="primary" icon="send" disabled={!draft.trim()} loading={sending}>
            Ask
          </Button>
        </form>
      </div>
    </div>
  );
}
