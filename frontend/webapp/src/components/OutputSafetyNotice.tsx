import { Box, Callout, Text } from '@radix-ui/themes';
import { AlertTriangle, CircleHelp, ShieldCheck } from 'lucide-react';
import type { OutputSafetyReview } from '../shared/types/outputSafety';

export default function OutputSafetyNotice({ review }: { readonly review: OutputSafetyReview }) {
  const unavailable = review.status !== 'reviewed';
  const color: 'amber' | 'red' = unavailable ? 'amber' : review.flagged ? 'red' : 'amber';
  const title = unavailable
    ? 'Automated safety review unavailable'
    : review.flagged
      ? 'Potential safety concerns flagged'
      : 'No concerns detected by automated review';
  const description = unavailable
    ? (review.message ?? 'Review this output manually; no safety conclusion was reached.')
    : review.flagged
      ? 'Review these concerns before relying on the generated output.'
      : 'This check can miss issues and is not a guarantee that the output is safe.';
  const Icon = unavailable ? CircleHelp : review.flagged ? AlertTriangle : ShieldCheck;

  return (
    <Callout.Root color={color} role={unavailable || review.flagged ? 'alert' : 'status'}>
      <Callout.Icon>
        <Icon size={16} />
      </Callout.Icon>
      <Callout.Text>
        <Text as="span" weight="bold">
          {title}
        </Text>
        <Text as="span" ml="2">
          {description}
        </Text>
      </Callout.Text>
      {review.concerns.length > 0 && (
        <Box asChild>
          <ul style={{ margin: '8px 0 0', paddingLeft: '20px' }}>
            {review.concerns.map((concern, index) => (
              <li key={`${index}-${concern}`}>{concern}</li>
            ))}
          </ul>
        </Box>
      )}
    </Callout.Root>
  );
}
