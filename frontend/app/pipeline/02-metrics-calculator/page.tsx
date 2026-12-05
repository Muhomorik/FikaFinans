import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(2);

export default function MetricsCalculatorPage() {
  return <StepPlaceholder step={getStep(2)} />;
}
