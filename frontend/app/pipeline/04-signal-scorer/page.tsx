import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(4);

export default function SignalScorerPage() {
  return <StepPlaceholder step={getStep(4)} />;
}
