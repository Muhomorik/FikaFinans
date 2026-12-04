/** Mirrors `PingApi` in FikaFinans.FunctionApp. `utc` is a DateTimeOffset → ISO 8601 with offset. */
export interface PingResponse {
  status: string;
  utc: string;
}
