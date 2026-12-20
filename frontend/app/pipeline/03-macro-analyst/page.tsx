import { StepPlaceholder } from "@/components/pipeline/step-placeholder";
import { getStep, getStepMetadata } from "@/lib/pipeline/steps";

export const metadata = getStepMetadata(3);

export default function MacroAnalystPage() {
  return <StepPlaceholder step={getStep(3)} />;
}
