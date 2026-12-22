import type { ProcessingStatus, Severity } from '../../api/types';
import { Badge } from './primitives';
import { Icon } from './Icon';

/** Processing status with an icon and a label, so the state never rests on colour alone. */
export function StatusBadge({ status }: { status: ProcessingStatus }) {
  switch (status) {
    case 'Completed':
      return (
        <Badge tone="good">
          <Icon name="check" size={12} /> Ready
        </Badge>
      );
    case 'Failed':
      return (
        <Badge tone="critical">
          <Icon name="alert" size={12} /> Failed
        </Badge>
      );
    case 'Processing':
      return (
        <Badge tone="accent">
          <Icon name="loader" size={12} spin /> Processing
        </Badge>
      );
    default:
      return (
        <Badge>
          <Icon name="loader" size={12} spin /> Queued
        </Badge>
      );
  }
}

export function SeverityBadge({ severity }: { severity: Severity }) {
  switch (severity) {
    case 'Critical':
      return (
        <Badge tone="critical">
          <Icon name="alert" size={12} /> Critical
        </Badge>
      );
    case 'Warning':
      return (
        <Badge tone="warning">
          <Icon name="alert" size={12} /> Warning
        </Badge>
      );
    default:
      return (
        <Badge>
          <Icon name="info" size={12} /> Info
        </Badge>
      );
  }
}

/** Says plainly whether a language model or the built-in generator wrote a piece of text. */
export function GeneratorBadge({ generatedBy, model }: { generatedBy?: string; model?: string }) {
  if (generatedBy === 'LanguageModel') {
    return (
      <Badge tone="accent">
        <Icon name="sparkles" size={12} /> {model ?? 'AI'}
      </Badge>
    );
  }

  return (
    <Badge>
      <Icon name="chart" size={12} /> Computed
    </Badge>
  );
}
