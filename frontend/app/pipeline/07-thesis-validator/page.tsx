import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(7);

export default function ThesisValidatorPage() {
  return <StepPlaceholder step={getStep(7)} />;
}
