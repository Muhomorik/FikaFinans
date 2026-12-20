import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(5);

export default function MacroAlignerPage() {
  return <StepPlaceholder step={getStep(5)} />;
}
