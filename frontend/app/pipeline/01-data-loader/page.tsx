import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(1);

export default function DataLoaderPage() {
  return <StepPlaceholder step={getStep(1)} />;
}
