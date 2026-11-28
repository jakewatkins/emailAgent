# emailClassifier

Processes email JSON files exported by emailAgent and classifies each email using a local LLM. Produces category files consumed by AgentServices and a CSV summary of all sender addresses.

## How it works

1. Reads email JSON files from `/Users/jakewatkins/temp/`
2. For each email, strips HTML from the body and sends the subject + body to the LLM for classification
3. Appends each result immediately to `classifier_progress.jsonl` (the checkpoint file)
4. After all emails are processed, resolves each sender address to a final category:
   - Address always classified the same way → that category
   - Address received conflicting classifications → `other`
5. Writes category `.txt` files and `emailAddressData.csv` to `/Users/jakewatkins/source/projects/emailAgent/data/`

If the script is interrupted at any point, it can be restarted and will skip emails already recorded in the checkpoint — no LLM calls are repeated.

## Setup

```bash
# create the virtual environment (one time only)
python3 -m venv tools/emailClassifier/.venv

# install dependencies
tools/emailClassifier/.venv/bin/pip install -r tools/emailClassifier/requirements.txt
```

## Usage

### Classify emails (normal run or resume after interruption)
```bash
tools/emailClassifier/.venv/bin/python3 tools/emailClassifier/classify_emails.py
```

### Regenerate output files from the checkpoint without calling the LLM
```bash
tools/emailClassifier/.venv/bin/python3 tools/emailClassifier/classify_emails.py --finalize
```
Use `--finalize` to check intermediate results mid-run, or to re-generate the output files if something went wrong after classification was complete.

## Output files

| File | Location | Description |
|------|----------|-------------|
| `spam.txt`, `shopping.txt`, `news.txt`, `personal.txt`, `recruiting.txt`, `other.txt` | `data/` | One sender address per line, grouped by final classification. Fed into AgentServices. |
| `emailAddressData.csv` | `data/` | Every unique sender address with occurrence count and all observed classifications. |
| `classifier_progress.jsonl` | `tools/emailClassifier/` | Checkpoint file — one JSON line per processed email. Safe to delete if you want to start over. |
| `classifier_YYYYMMDD_HHMMSS.log` | `tools/emailClassifier/` | Timestamped log file for each run. |

### emailAddressData.csv format

```
address, count, classifications
offers@e-offers.dominos.com, 5, shopping
reply@e.vans.com, 3, spam|shopping
newsletter@parlermailer.com, 2, news
```

The `classifications` field is pipe-separated and shows every distinct category the LLM returned for that address. Addresses with more than one classification end up in `other.txt`. This field is useful for identifying addresses that may need to be manually reviewed and added to AgentServices data.

## LLM endpoint

Uses the OpenAI-compatible API hosted by omlx at `http://lanevo.local:9080/v1` with model `gemma-4-26b-a4b-it-UD-MLX-4bit`. No API key is required.

## Starting over

To re-classify everything from scratch, delete the checkpoint file:

```bash
rm tools/emailClassifier/classifier_progress.jsonl
```
