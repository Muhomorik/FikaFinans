import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(9);

export default function UniverseEnricherPage() {
  return <StepPlaceholder step={getStep(9)} />;
}
