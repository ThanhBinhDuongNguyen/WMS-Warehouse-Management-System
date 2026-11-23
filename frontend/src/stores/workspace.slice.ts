import { createSlice, type PayloadAction } from "@reduxjs/toolkit";

export type Section = "overview" | "receipts" | "operations" | "inventory" | "rma" | "reports" | "configuration";

const workspaceSlice = createSlice({
  name: "workspace",
  initialState: { section: "overview" as Section, notice: "" },
  reducers: {
    navigate: (state, action: PayloadAction<Section>) => { state.section = action.payload; },
    notify: (state, action: PayloadAction<string>) => { state.notice = action.payload; },
    clearNotice: state => { state.notice = ""; },
  },
});

export const { navigate, notify, clearNotice } = workspaceSlice.actions;
export default workspaceSlice.reducer;
